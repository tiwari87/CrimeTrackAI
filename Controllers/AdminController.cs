using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using CrimeTrackAI.Data;
using CrimeTrackAI.Models;
using CrimeTrackAI.Services;

namespace CrimeTrackAI.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<AdminController> _logger;
    private readonly IEvidenceService _evidenceService;
    private readonly INcrbAnalyticsService _ncrbAnalyticsService;

    public AdminController(
        ApplicationDbContext context,
        ILogger<AdminController> logger,
        IEvidenceService evidenceService,
        INcrbAnalyticsService ncrbAnalyticsService)
    {
        _context = context;
        _logger = logger;
        _evidenceService = evidenceService;
        _ncrbAnalyticsService = ncrbAnalyticsService;
    }

    // ==========================================
    // ADMIN DASHBOARD
    // ==========================================

    /// <summary>
    /// Displays the Admin Command Centre dashboard with system-wide operational
    /// metrics and the most recent complaints filed across the platform.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            // ── Live Metrics ────────────────────────────────────────────────
            var totalCitizens = await _context.Citizens
                .AsNoTracking()
                .CountAsync();

            var totalPoliceOfficers = await _context.PoliceOfficers
                .AsNoTracking()
                .CountAsync();

            var activePoliceOfficers = await _context.PoliceOfficers
                .AsNoTracking()
                .CountAsync(p => p.IsActive);

            var totalComplaints = await _context.CrimeReports
                .AsNoTracking()
                .CountAsync();

            var unassignedComplaints = await _context.CrimeReports
                .AsNoTracking()
                .CountAsync(r => r.AssignedPoliceOfficerId == null);

            var totalEvidenceFiles = await _context.Evidences
                .AsNoTracking()
                .CountAsync();

            // ── Recent Complaints ───────────────────────────────────────────
            var recentComplaints = await _context.CrimeReports
                .Include(r => r.Citizen)
                .AsNoTracking()
                .OrderByDescending(r => r.CreatedAt)
                .Take(10)
                .ToListAsync();

            // ── Pass to View ────────────────────────────────────────────────
            ViewBag.TotalCitizens = totalCitizens;
            ViewBag.TotalPoliceOfficers = totalPoliceOfficers;
            ViewBag.ActivePoliceOfficers = activePoliceOfficers;
            ViewBag.TotalComplaints = totalComplaints;
            ViewBag.UnassignedComplaints = unassignedComplaints;
            ViewBag.TotalEvidenceFiles = totalEvidenceFiles;

            _logger.LogInformation(
                "Admin Dashboard loaded. Citizens: {Citizens}, Officers: {Officers}, Complaints: {Complaints}, Unassigned: {Unassigned}.",
                totalCitizens, totalPoliceOfficers, totalComplaints, unassignedComplaints);

            return View(recentComplaints);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unexpected error occurred while loading the Admin Dashboard.");
            TempData["ErrorMessage"] = "An error occurred while loading the dashboard. Please try again.";
            return View(new System.Collections.Generic.List<CrimeReport>());
        }
    }

    // ==========================================
    // POLICE MANAGEMENT — OFFICER LIST
    // ==========================================

    /// <summary>
    /// Displays all registered Police Officers in a management table with
    /// status badges and action links.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> PoliceManagement()
    {
        var officers = await _context.PoliceOfficers
            .AsNoTracking()
            .OrderBy(p => p.FullName)
            .ToListAsync();

        ViewBag.ActiveCount = officers.Count(p => p.IsActive);
        ViewBag.InactiveCount = officers.Count(p => !p.IsActive);

        _logger.LogInformation("Admin loaded Police Management. Total officers: {Count}.", officers.Count);

        return View(officers);
    }

    // ==========================================
    // POLICE MANAGEMENT — OFFICER DETAILS
    // ==========================================

    /// <summary>
    /// Displays the full profile of a specific Police Officer, including
    /// the count of complaints currently assigned to that officer.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> OfficerDetails(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var officer = await _context.PoliceOfficers
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);

        if (officer == null)
        {
            _logger.LogWarning("Admin requested details for non-existent Officer #{OfficerId}.", id);
            return NotFound();
        }

        // Count complaints assigned to this officer
        var assignedComplaints = await _context.CrimeReports
            .AsNoTracking()
            .CountAsync(r => r.AssignedPoliceOfficerId == id);

        ViewBag.AssignedComplaints = assignedComplaints;

        _logger.LogInformation("Admin viewed details for Officer #{OfficerId} ({BadgeNumber}).", id, officer.BadgeNumber);

        return View(officer);
    }

    // ==========================================
    // POLICE MANAGEMENT — TOGGLE ACTIVE STATUS
    // ==========================================

    /// <summary>
    /// Toggles the IsActive status of a Police Officer. Deactivated officers
    /// are blocked from logging into the Police portal and accessing any
    /// police-restricted actions. Anti-forgery validated.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleOfficerStatus(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        // Load as tracked entity so EF can persist changes
        var officer = await _context.PoliceOfficers
            .FirstOrDefaultAsync(p => p.Id == id);

        if (officer == null)
        {
            _logger.LogWarning("Admin attempted to toggle status for non-existent Officer #{OfficerId}.", id);
            return NotFound();
        }

        var previousStatus = officer.IsActive;
        officer.IsActive = !officer.IsActive;

        await _context.SaveChangesAsync();

        var newStatusLabel = officer.IsActive ? "Active" : "Inactive";
        _logger.LogInformation(
            "Admin toggled Officer #{OfficerId} ({BadgeNumber}) from {Previous} to {New}.",
            id, officer.BadgeNumber, previousStatus ? "Active" : "Inactive", newStatusLabel);

        TempData["SuccessMessage"] = $"Officer \"{officer.FullName}\" (Badge: {officer.BadgeNumber}) is now {newStatusLabel}.";
        return RedirectToAction(nameof(OfficerDetails), new { id });
    }

    // ==========================================
    // COMPLAINT MANAGEMENT — COMPLAINT LIST
    // ==========================================

    /// <summary>
    /// Displays all crime complaints with filtering by status and crime type,
    /// and server-side pagination. Includes Citizen and Assigned Officer data.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Complaints(string? status, string? crimeType, int page = 1)
    {
        try
        {
            const int pageSize = 15;
            if (page < 1) page = 1;

            // ── Base query ──────────────────────────────────────────────────
            var query = _context.CrimeReports
                .Include(r => r.Citizen)
                .Include(r => r.AssignedPoliceOfficer)
                .AsNoTracking()
                .AsQueryable();

            // ── Apply filters ───────────────────────────────────────────────
            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(r => r.Status == status);
            }

            if (!string.IsNullOrWhiteSpace(crimeType))
            {
                query = query.Where(r => r.CrimeType == crimeType);
            }

            // ── Counts ──────────────────────────────────────────────────────
            var totalRecords = await query.CountAsync();
            var totalPages = (int)Math.Ceiling((double)totalRecords / pageSize);
            if (page > totalPages && totalPages > 0) page = totalPages;

            // ── Paginated results ───────────────────────────────────────────
            var complaints = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            // ── Distinct values for filter dropdowns ────────────────────────
            var allStatuses = await _context.CrimeReports
                .AsNoTracking()
                .Select(r => r.Status)
                .Distinct()
                .OrderBy(s => s)
                .ToListAsync();

            var allCrimeTypes = await _context.CrimeReports
                .AsNoTracking()
                .Select(r => r.CrimeType)
                .Distinct()
                .OrderBy(t => t)
                .ToListAsync();

            // ── Pass to View ────────────────────────────────────────────────
            ViewBag.CurrentStatus = status;
            ViewBag.CurrentCrimeType = crimeType;
            ViewBag.AllStatuses = allStatuses;
            ViewBag.AllCrimeTypes = allCrimeTypes;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = totalPages;
            ViewBag.TotalRecords = totalRecords;

            _logger.LogInformation(
                "Admin loaded Complaint Management. Filters: Status={Status}, CrimeType={CrimeType}. Page {Page}/{TotalPages}. Total: {Total}.",
                status ?? "All", crimeType ?? "All", page, totalPages, totalRecords);

            return View(complaints);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unexpected error occurred while loading the Complaint Management page.");
            TempData["ErrorMessage"] = "An error occurred while loading complaints. Please try again.";
            return View(new System.Collections.Generic.List<CrimeReport>());
        }
    }

    // ==========================================
    // COMPLAINT MANAGEMENT — COMPLAINT DETAILS
    // ==========================================

    /// <summary>
    /// Displays the full case dossier for a specific complaint, including
    /// citizen details, assigned officer details, and evidence metadata.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ComplaintDetails(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var complaint = await _context.CrimeReports
            .Include(r => r.Citizen)
            .Include(r => r.AssignedPoliceOfficer)
            .Include(r => r.Evidences)
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id);

        if (complaint == null)
        {
            _logger.LogWarning("Admin requested details for non-existent Complaint #{ComplaintId}.", id);
            return NotFound();
        }

        var activeOfficers = await _context.PoliceOfficers
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.FullName)
            .ToListAsync();

        ViewBag.ActiveOfficers = activeOfficers;

        _logger.LogInformation("Admin viewed details for Complaint #{ComplaintId} ({CrimeType}).", id, complaint.CrimeType);

        return View(complaint);
    }

    // ==========================================
    // COMPLAINT MANAGEMENT — ASSIGN OFFICER
    // ==========================================

    /// <summary>
    /// Assigns or reassigns a complaint to an active Police Officer.
    /// Rejects non-existent or inactive officers. Updates early statuses
    /// ("Complaint Received" / "Under Review") to "Assigned to Officer"
    /// without overwriting later investigation statuses.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignOfficer(int id, int officerId)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var complaint = await _context.CrimeReports
            .FirstOrDefaultAsync(r => r.Id == id);

        if (complaint == null)
        {
            _logger.LogWarning("Admin attempted to assign non-existent Complaint #{ComplaintId}.", id);
            return NotFound();
        }

        if (officerId <= 0)
        {
            TempData["ErrorMessage"] = "Please select a valid active police officer.";
            return RedirectToAction(nameof(ComplaintDetails), new { id });
        }

        var officer = await _context.PoliceOfficers
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == officerId);

        if (officer == null)
        {
            _logger.LogWarning("Admin attempted to assign Complaint #{ComplaintId} to non-existent Officer #{OfficerId}.", id, officerId);
            TempData["ErrorMessage"] = "Selected police officer was not found.";
            return RedirectToAction(nameof(ComplaintDetails), new { id });
        }

        if (!officer.IsActive)
        {
            _logger.LogWarning("Admin attempted to assign Complaint #{ComplaintId} to inactive Officer #{OfficerId} ({BadgeNumber}).",
                id, officer.Id, officer.BadgeNumber);
            TempData["ErrorMessage"] = $"Officer \"{officer.FullName}\" (Badge: {officer.BadgeNumber}) is inactive and cannot be assigned complaints.";
            return RedirectToAction(nameof(ComplaintDetails), new { id });
        }

        var isReassignment = complaint.AssignedPoliceOfficerId.HasValue;
        complaint.AssignedPoliceOfficerId = officer.Id;

        if (string.Equals(complaint.Status, "Complaint Received", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(complaint.Status, "Under Review", StringComparison.OrdinalIgnoreCase))
        {
            complaint.Status = "Assigned to Officer";
        }

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Admin {Action} Complaint #{ComplaintId} to Officer #{OfficerId} ({BadgeNumber}).",
            isReassignment ? "reassigned" : "assigned", id, officer.Id, officer.BadgeNumber);

        TempData["SuccessMessage"] =
            $"Complaint CR-{complaint.Id:D5} {(isReassignment ? "reassigned" : "assigned")} to {officer.FullName} (Badge: {officer.BadgeNumber}).";

        return RedirectToAction(nameof(ComplaintDetails), new { id });
    }

    // ==========================================
    // COMPLAINT MANAGEMENT — DOWNLOAD EVIDENCE
    // ==========================================

    /// <summary>
    /// Streams an evidence file to the Admin user. Verifies file existence
    /// using IEvidenceService and does not expose physical storage paths.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> DownloadEvidence(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        try
        {
            // 1. Load the Evidence record
            var evidence = await _context.Evidences
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id);

            if (evidence == null)
            {
                _logger.LogWarning("Admin requested download for non-existent Evidence #{EvidenceId}.", id);
                return NotFound();
            }

            // 2. Verify the evidence file exists via IEvidenceService
            if (string.IsNullOrWhiteSpace(evidence.FilePath) || !_evidenceService.FileExists(evidence.FilePath))
            {
                _logger.LogWarning("Physical file missing for Evidence #{EvidenceId} (Path: {FilePath}).", id, evidence.FilePath);
                TempData["ErrorMessage"] = "The evidence file could not be found on the server.";
                return RedirectToAction(nameof(ComplaintDetails), new { id = evidence.CrimeReportId });
            }

            // 3. Resolve physical path securely through IEvidenceService
            var physicalPath = _evidenceService.GetPhysicalPath(evidence.FilePath);
            if (string.IsNullOrWhiteSpace(physicalPath) || !System.IO.File.Exists(physicalPath))
            {
                _logger.LogWarning("Failed to resolve valid physical path for Evidence #{EvidenceId}.", id);
                TempData["ErrorMessage"] = "The evidence file could not be accessed.";
                return RedirectToAction(nameof(ComplaintDetails), new { id = evidence.CrimeReportId });
            }

            // 4. Determine content type
            var contentType = GetContentType(physicalPath, evidence.FileType);

            // 5. Generate safe download filename
            var downloadFileName = SanitizeDownloadFileName(evidence.FileName, Path.GetExtension(physicalPath));

            _logger.LogInformation("Admin downloaded Evidence #{EvidenceId} from Complaint #{ReportId}.", id, evidence.CrimeReportId);

            // 6. Stream file securely with range processing
            return PhysicalFile(physicalPath, contentType, downloadFileName, enableRangeProcessing: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error during admin evidence download for Evidence #{EvidenceId}.", id);
            return StatusCode(500, "An unexpected error occurred while retrieving the evidence file.");
        }
    }

    // ── Private helpers (mirrors PoliceController implementations) ────────────────

    private static string GetContentType(string filePath, string? fallbackFileType)
    {
        var extension = Path.GetExtension(filePath)?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) && !string.IsNullOrWhiteSpace(fallbackFileType))
        {
            extension = fallbackFileType.StartsWith(".") ? fallbackFileType.ToLowerInvariant() : "." + fallbackFileType.ToLowerInvariant();
        }

        return extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png"            => "image/png",
            ".pdf"            => "application/pdf",
            _                 => "application/octet-stream"
        };
    }

    private static string SanitizeDownloadFileName(string? originalFileName, string fallbackExtension)
    {
        if (string.IsNullOrWhiteSpace(originalFileName))
        {
            return $"evidence_{DateTime.UtcNow:yyyyMMddHHmmss}{fallbackExtension}";
        }

        var fileNameOnly = Path.GetFileName(originalFileName);
        var invalidChars = Path.GetInvalidFileNameChars();
        var cleanChars = fileNameOnly.Where(c => !invalidChars.Contains(c)).ToArray();
        var sanitized = new string(cleanChars).Trim();

        if (string.IsNullOrWhiteSpace(sanitized))
        {
            sanitized = "evidence_file";
        }

        if (!Path.HasExtension(sanitized) && !string.IsNullOrWhiteSpace(fallbackExtension))
        {
            sanitized += fallbackExtension;
        }

        return sanitized;
    }

    // ==========================================
    // CYBER FRAUD MANAGEMENT — REPORT LIST
    // ==========================================

    /// <summary>
    /// Displays all cyber fraud reports with optional status filter and pagination.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> CyberFraudReports(string? status, int page = 1)
    {
        try
        {
            const int pageSize = 15;
            if (page < 1) page = 1;

            var query = _context.CyberFraudReports
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(r => r.Status == status);
            }

            var totalRecords = await query.CountAsync();
            var totalPages = (int)Math.Ceiling((double)totalRecords / pageSize);
            if (page > totalPages && totalPages > 0) page = totalPages;

            var reports = await query
                .OrderByDescending(r => r.ReportedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var allStatuses = await _context.CyberFraudReports
                .AsNoTracking()
                .Select(r => r.Status)
                .Distinct()
                .OrderBy(s => s)
                .ToListAsync();

            ViewBag.CurrentStatus = status;
            ViewBag.AllStatuses = allStatuses;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = totalPages;
            ViewBag.TotalRecords = totalRecords;

            _logger.LogInformation(
                "Admin loaded Cyber Fraud Reports. Filter: Status={Status}. Page {Page}/{TotalPages}. Total: {Total}.",
                status ?? "All", page, totalPages, totalRecords);

            return View(reports);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading Cyber Fraud Reports page.");
            TempData["ErrorMessage"] = "An error occurred while loading cyber fraud reports.";
            return View(new System.Collections.Generic.List<CyberFraudReport>());
        }
    }

    // ==========================================
    // CYBER FRAUD MANAGEMENT — REPORT DETAILS
    // ==========================================

    /// <summary>
    /// Displays the full details of a specific cyber fraud report.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> CyberFraudDetails(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        var report = await _context.CyberFraudReports
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id);

        if (report == null)
        {
            _logger.LogWarning("Admin requested details for non-existent Cyber Fraud Report #{ReportId}.", id);
            return NotFound();
        }

        ViewBag.AllowedStatuses = new System.Collections.Generic.List<string>
        {
            "Reported",
            "Under Review",
            "Investigation in Progress",
            "Resolved",
            "Closed"
        };

        _logger.LogInformation("Admin viewed Cyber Fraud Report #{ReportId} ({ComplaintNumber}).", id, report.ComplaintNumber);

        return View(report);
    }

    // ==========================================
    // CYBER FRAUD MANAGEMENT — UPDATE STATUS
    // ==========================================

    /// <summary>
    /// Updates the status of a cyber fraud report. POST-only with anti-forgery.
    /// Only allows the five canonical status values.
    /// </summary>
    private static readonly HashSet<string> AllowedCyberFraudStatuses = new(StringComparer.Ordinal)
    {
        "Reported",
        "Under Review",
        "Investigation in Progress",
        "Resolved",
        "Closed"
    };

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateCyberFraudStatus(int id, string status)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(status) || !AllowedCyberFraudStatuses.Contains(status))
        {
            _logger.LogWarning("Invalid cyber fraud status '{Status}' submitted for Report #{ReportId}.", status, id);
            TempData["ErrorMessage"] = "Invalid status value. Please select a valid status.";
            return RedirectToAction(nameof(CyberFraudDetails), new { id });
        }

        var report = await _context.CyberFraudReports
            .FirstOrDefaultAsync(r => r.Id == id);

        if (report == null)
        {
            _logger.LogWarning("Admin attempted to update status for non-existent Cyber Fraud Report #{ReportId}.", id);
            return NotFound();
        }

        var previousStatus = report.Status;
        report.Status = status;

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Admin updated Cyber Fraud Report #{ReportId} ({ComplaintNumber}) from '{Previous}' to '{New}'.",
            id, report.ComplaintNumber, previousStatus, status);

        TempData["SuccessMessage"] = $"Report {report.ComplaintNumber} status updated to \"{status}\".";
        return RedirectToAction(nameof(CyberFraudDetails), new { id });
    }

    // ==========================================
    // NCRB CRIME ANALYTICS DASHBOARD
    // ==========================================

    /// <summary>
    /// Displays the Admin-only NCRB Crime Analytics Dashboard, keeping Official NCRB
    /// Reference Data strictly separated from CrimeTrackAI LocalDB prototype metrics.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> NcrbAnalytics(
        int? selectedYear,
        string? selectedState,
        string? selectedCategory)
    {
        try
        {
            var viewModel = await _ncrbAnalyticsService.GetAnalyticsDashboardAsync(
                selectedYear,
                selectedState,
                selectedCategory,
                HttpContext.RequestAborted);

            _logger.LogInformation(
                "Admin loaded NCRB Analytics Dashboard. OfficialDataLoaded: {Loaded}, PlatformReports: {Reports}.",
                viewModel.OfficialNcrbData.Metadata.IsOfficialDataLoaded,
                viewModel.PlatformAnalytics.TotalCrimeReports);

            return View(viewModel);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "An unexpected error occurred while loading the NCRB Crime Analytics Dashboard.");
            TempData["ErrorMessage"] = "An error occurred while loading the analytics dashboard. Please try again.";
            return View(new NcrbAnalyticsViewModel());
        }
    }
}
