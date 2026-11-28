using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using CrimeTrackAI.Data;
using CrimeTrackAI.Models;

namespace CrimeTrackAI.Services;

/// <summary>
/// Provides separated access to Official NCRB Reference Data (from JSON) and
/// live CrimeTrackAI prototype analytics (from LocalDB via AsNoTracking projections).
/// </summary>
public class NcrbAnalyticsService : INcrbAnalyticsService
{
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<NcrbAnalyticsService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public NcrbAnalyticsService(
        ApplicationDbContext context,
        IWebHostEnvironment environment,
        ILogger<NcrbAnalyticsService> logger)
    {
        _context = context;
        _environment = environment;
        _logger = logger;
    }

    public async Task<NcrbAnalyticsViewModel> GetAnalyticsDashboardAsync(
        int? selectedYear = null,
        string? selectedState = null,
        string? selectedCategory = null,
        CancellationToken cancellationToken = default)
    {
        var officialData = await LoadOfficialNcrbDataAsync(
            selectedYear,
            selectedState,
            selectedCategory,
            cancellationToken);

        var platformAnalytics = await GetPlatformAnalyticsAsync(cancellationToken);

        return new NcrbAnalyticsViewModel
        {
            OfficialNcrbData = officialData,
            PlatformAnalytics = platformAnalytics,
            SelectedYear = selectedYear,
            SelectedState = string.IsNullOrWhiteSpace(selectedState) ? null : selectedState.Trim(),
            SelectedCategory = string.IsNullOrWhiteSpace(selectedCategory) ? null : selectedCategory.Trim()
        };
    }

    public async Task<NcrbReferenceDataset> LoadOfficialNcrbDataAsync(
        int? selectedYear = null,
        string? selectedState = null,
        string? selectedCategory = null,
        CancellationToken cancellationToken = default)
    {
        var filePath = ResolveSafeDatasetPath();
        if (filePath == null || !File.Exists(filePath))
        {
            _logger.LogWarning("Official NCRB reference dataset file was not found at expected App_Data/NcrbData path.");
            return CreateUnavailableDataset("NCRB Reference File Not Found");
        }

        try
        {
            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Length == 0)
            {
                _logger.LogWarning("Official NCRB reference dataset file is empty.");
                return CreateUnavailableDataset("NCRB Reference File Empty");
            }

            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);

            var dataset = await JsonSerializer.DeserializeAsync<NcrbReferenceDataset>(
                stream,
                JsonOptions,
                cancellationToken);

            if (dataset == null)
            {
                _logger.LogWarning("Official NCRB reference dataset deserialized to null.");
                return CreateUnavailableDataset("Invalid NCRB Dataset Format");
            }

            dataset.Metadata ??= new NcrbSourceMetadata();
            dataset.StateWiseStats ??= new List<NcrbStateCrimeStat>();
            dataset.CategoryWiseStats ??= new List<NcrbCategoryCrimeStat>();
            dataset.YearWiseTrends ??= new List<NcrbYearTrendStat>();

            // Collect filter options from the full dataset before filtering
            dataset.AvailableYears = dataset.StateWiseStats.Select(s => s.Year)
                .Concat(dataset.CategoryWiseStats.Select(c => c.Year))
                .Concat(dataset.YearWiseTrends.Select(y => y.Year))
                .Where(y => y > 0)
                .Distinct()
                .OrderByDescending(y => y)
                .ToList();

            dataset.AvailableStates = dataset.StateWiseStats
                .Select(s => s.StateName)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s)
                .ToList();

            dataset.AvailableCategories = dataset.CategoryWiseStats
                .Select(c => c.CategoryName)
                .Concat(dataset.StateWiseStats.Select(s => s.Category ?? string.Empty))
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            // Determine whether any official statistics are actually present
            var hasRows = dataset.StateWiseStats.Count > 0
                || dataset.CategoryWiseStats.Count > 0
                || dataset.YearWiseTrends.Count > 0;

            if (!hasRows)
            {
                dataset.Metadata.IsOfficialDataLoaded = false;
                if (string.IsNullOrWhiteSpace(dataset.Metadata.VerificationStatus))
                {
                    dataset.Metadata.VerificationStatus = "Awaiting Official NCRB Data Import";
                }
            }

            // Apply optional filters without mutating the underlying file
            if (selectedYear.HasValue)
            {
                dataset.StateWiseStats = dataset.StateWiseStats
                    .Where(s => s.Year == selectedYear.Value)
                    .ToList();

                dataset.CategoryWiseStats = dataset.CategoryWiseStats
                    .Where(c => c.Year == selectedYear.Value)
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(selectedState))
            {
                var stateFilter = selectedState.Trim();
                dataset.StateWiseStats = dataset.StateWiseStats
                    .Where(s => string.Equals(s.StateName, stateFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(selectedCategory))
            {
                var categoryFilter = selectedCategory.Trim();
                dataset.CategoryWiseStats = dataset.CategoryWiseStats
                    .Where(c => string.Equals(c.CategoryName, categoryFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                dataset.StateWiseStats = dataset.StateWiseStats
                    .Where(s => string.IsNullOrWhiteSpace(s.Category) ||
                                string.Equals(s.Category, categoryFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            return dataset;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Invalid JSON in official NCRB reference dataset.");
            return CreateUnavailableDataset("Invalid NCRB JSON Format");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Unexpected error reading official NCRB reference dataset.");
            return CreateUnavailableDataset("Unable to Load NCRB Dataset");
        }
    }

    public async Task<PlatformCrimeAnalytics> GetPlatformAnalyticsAsync(
        CancellationToken cancellationToken = default)
    {
        // Query only aggregate counts and non-PII fields via AsNoTracking()
        var totalCrimeReports = await _context.CrimeReports
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var unassignedComplaints = await _context.CrimeReports
            .AsNoTracking()
            .CountAsync(r => r.AssignedPoliceOfficerId == null, cancellationToken);

        var totalCyberFraudReports = await _context.CyberFraudReports
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var totalCitizens = await _context.Citizens
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var totalPoliceOfficers = await _context.PoliceOfficers
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var activePoliceOfficers = await _context.PoliceOfficers
            .AsNoTracking()
            .CountAsync(p => p.IsActive, cancellationToken);

        var categoryBreakdown = await _context.CrimeReports
            .AsNoTracking()
            .GroupBy(r => r.CrimeType)
            .Select(g => new PlatformCategoryCount
            {
                Category = g.Key,
                Count = g.Count()
            })
            .OrderByDescending(x => x.Count)
            .ToListAsync(cancellationToken);

        var statusBreakdown = await _context.CrimeReports
            .AsNoTracking()
            .GroupBy(r => r.Status)
            .Select(g => new PlatformStatusCount
            {
                Status = g.Key,
                Count = g.Count()
            })
            .OrderByDescending(x => x.Count)
            .ToListAsync(cancellationToken);

        var rawMonthly = await _context.CrimeReports
            .AsNoTracking()
            .GroupBy(r => new { r.CreatedAt.Year, r.CreatedAt.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Count = g.Count()
            })
            .OrderBy(x => x.Year)
            .ThenBy(x => x.Month)
            .ToListAsync(cancellationToken);

        var monthlyTrend = rawMonthly
            .Select(m => new PlatformMonthlyCount
            {
                Year = m.Year,
                Month = m.Month,
                MonthLabel = new DateTime(m.Year, m.Month, 1).ToString("MMM yyyy", CultureInfo.InvariantCulture),
                Count = m.Count
            })
            .ToList();

        var cyberFraudBreakdown = await _context.CyberFraudReports
            .AsNoTracking()
            .GroupBy(f => f.FraudType)
            .Select(g => new PlatformCategoryCount
            {
                Category = g.Key,
                Count = g.Count()
            })
            .OrderByDescending(x => x.Count)
            .ToListAsync(cancellationToken);

        return new PlatformCrimeAnalytics
        {
            IsSimulatedPrototypeData = true,
            Disclaimer = "Simulated CrimeTrackAI prototype data from LocalDB. Not official NCRB statistics.",
            TotalCrimeReports = totalCrimeReports,
            TotalCyberFraudReports = totalCyberFraudReports,
            TotalCitizens = totalCitizens,
            TotalPoliceOfficers = totalPoliceOfficers,
            ActivePoliceOfficers = activePoliceOfficers,
            UnassignedComplaints = unassignedComplaints,
            CategoryBreakdown = categoryBreakdown,
            StatusBreakdown = statusBreakdown,
            MonthlyTrend = monthlyTrend,
            CyberFraudTypeBreakdown = cyberFraudBreakdown
        };
    }

    private string? ResolveSafeDatasetPath()
    {
        var baseDir = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "App_Data", "NcrbData"));
        var baseDirWithSep = baseDir.EndsWith(Path.DirectorySeparatorChar.ToString())
            ? baseDir
            : baseDir + Path.DirectorySeparatorChar;

        var candidate = Path.GetFullPath(Path.Combine(baseDir, "ncrb_reference_data.json"));
        if (!candidate.StartsWith(baseDirWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return candidate;
    }

    private static NcrbReferenceDataset CreateUnavailableDataset(string status)
    {
        return new NcrbReferenceDataset
        {
            Metadata = new NcrbSourceMetadata
            {
                VerificationStatus = status,
                IsOfficialDataLoaded = false
            }
        };
    }
}
