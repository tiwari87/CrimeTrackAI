using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using CrimeTrackAI.Data;
using CrimeTrackAI.Models;
using CrimeTrackAI.Services;

namespace CrimeTrackAI.Controllers;

[Authorize(Roles = "Citizen")]
public class CrimeReportController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IEvidenceService _evidenceService;
    private readonly IAiAnalysisService _aiAnalysisService;
    private readonly ILogger<CrimeReportController> _logger;

    public CrimeReportController(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        IEvidenceService evidenceService,
        IAiAnalysisService aiAnalysisService,
        ILogger<CrimeReportController> logger)
    {
        _context = context;
        _userManager = userManager;
        _evidenceService = evidenceService;
        _aiAnalysisService = aiAnalysisService;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Create()
    {
        var model = new CrimeReportViewModel
        {
            IncidentDate = DateTime.Today
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CrimeReportViewModel model)
    {
        // 1. Validate CrimeType against canonical category allowlist
        if (!string.IsNullOrWhiteSpace(model.CrimeType) &&
            !IAiAnalysisService.CanonicalCrimeCategories.Any(c =>
                string.Equals(c, model.CrimeType.Trim(), StringComparison.Ordinal)))
        {
            ModelState.AddModelError(nameof(model.CrimeType), "Please select a valid crime category from the list.");
        }

        // 2. Pre-validate evidence file if an attachment is provided
        if (model.Evidence != null && model.Evidence.Length > 0)
        {
            var (isValid, errorMessage) = await _evidenceService.ValidateEvidenceAsync(model.Evidence);
            if (!isValid)
            {
                ModelState.AddModelError(nameof(model.Evidence), errorMessage ?? "Invalid evidence file.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // 2. Resolve the authenticated user's email securely from Identity
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Authenticated user identity or email could not be resolved during crime report creation.");
            return RedirectToAction("Login", "Account");
        }

        // 3. Retrieve the corresponding Citizen profile using verified email mapping (no UserId property exists on Citizen)
        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            _logger.LogWarning("Citizen profile record not found in database for email: {Email}", email);
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Dashboard", "Citizen");
        }

        // 4. Securely save evidence file outside wwwroot before beginning database transaction
        EvidenceUploadResult? uploadResult = null;
        if (model.Evidence != null && model.Evidence.Length > 0)
        {
            uploadResult = await _evidenceService.SaveEvidenceAsync(model.Evidence);
            if (!uploadResult.IsSuccess)
            {
                ModelState.AddModelError(nameof(model.Evidence), uploadResult.ErrorMessage ?? "Failed to save evidence file.");
                return View(model);
            }
        }

        // 5. Atomic database persistence using EF Core database transaction
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            // Map ViewModel to CrimeReport entity
            var crimeReport = new CrimeReport
            {
                CitizenId = citizen.Id,
                CrimeType = model.CrimeType.Trim(),
                Description = model.Description.Trim(),
                IncidentLocation = model.IncidentLocation.Trim(),
                IncidentDate = model.IncidentDate,
                Status = "Complaint Received",
                CreatedAt = DateTime.UtcNow,
                EvidenceFilePath = uploadResult?.StoredFilePath
            };

            // Save CrimeReport to obtain generated Id
            _context.CrimeReports.Add(crimeReport);
            await _context.SaveChangesAsync();

            // If evidence file exists, link and persist the Evidence record
            if (uploadResult != null && !string.IsNullOrWhiteSpace(uploadResult.StoredFilePath))
            {
                var evidenceRecord = new Evidence
                {
                    CrimeReportId = crimeReport.Id,
                    FileName = uploadResult.OriginalFileName ?? uploadResult.StoredFileName ?? "evidence_file",
                    FilePath = uploadResult.StoredFilePath,
                    FileType = uploadResult.FileType ?? Path.GetExtension(uploadResult.StoredFileName) ?? string.Empty,
                    UploadedAt = DateTime.UtcNow
                };

                _context.Evidences.Add(evidenceRecord);
                await _context.SaveChangesAsync();
            }

            // Commit atomic transaction
            await transaction.CommitAsync();

            _logger.LogInformation("Crime report #{ReportId} successfully committed by Citizen #{CitizenId} ({Email}). Evidence attached: {HasEvidence}",
                crimeReport.Id, citizen.Id, email, uploadResult != null);

            TempData["SuccessMessage"] = "Your crime report has been submitted successfully and assigned for investigation review.";
            return RedirectToAction("Dashboard", "Citizen");
        }
        catch (Exception ex)
        {
            // Roll back database transaction
            await transaction.RollbackAsync();

            _logger.LogError(ex, "Database transaction rolled back while saving crime report for citizen email: {Email}", email);

            // Clean up disk storage: delete uploaded physical file to prevent orphaned evidence
            if (uploadResult?.StoredFilePath != null)
            {
                _evidenceService.DeleteEvidence(uploadResult.StoredFilePath);
                _logger.LogInformation("Deleted physical evidence file {FilePath} following database transaction rollback.", uploadResult.StoredFilePath);
            }

            ModelState.AddModelError(string.Empty, "An unexpected error occurred while processing your crime report. Please try again later.");
            return View(model);
        }
    }

    /// <summary>
    /// Securely downloads an evidence file associated with a citizen's crime report.
    /// Access is restricted to the complaint owner.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> DownloadEvidence(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        string? email = null;
        try
        {
            // 1. Resolve authenticated Identity user's email
            var user = await _userManager.GetUserAsync(User);
            email = user?.Email ?? User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
            {
                _logger.LogWarning("Authenticated user identity or email could not be resolved during evidence download.");
                return RedirectToAction("Login", "Account");
            }

            // 2. Retrieve Citizen profile corresponding to authenticated user
            var citizen = await _context.Citizens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Email == email);

            if (citizen == null)
            {
                _logger.LogWarning("Citizen profile record not found for email: {Email} during evidence download attempt.", email);
                return Forbid();
            }

            // 3. Fetch Evidence record with its related CrimeReport
            var evidence = await _context.Evidences
                .Include(e => e.CrimeReport)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id);

            if (evidence == null)
            {
                _logger.LogWarning("Evidence with ID {EvidenceId} was not found.", id);
                return NotFound();
            }

            // 4. Verify related CrimeReport ownership (with fallback query if navigation property was not loaded)
            var crimeReport = evidence.CrimeReport;
            if (crimeReport == null)
            {
                crimeReport = await _context.CrimeReports
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Id == evidence.CrimeReportId);
            }

            if (crimeReport == null)
            {
                _logger.LogWarning("Associated CrimeReport #{ReportId} for Evidence #{EvidenceId} was not found.", evidence.CrimeReportId, id);
                return NotFound();
            }

            // 5. Ownership verification: ensure report belongs to authenticated citizen
            if (crimeReport.CitizenId != citizen.Id)
            {
                _logger.LogWarning("Access denied: Citizen #{CitizenId} ({Email}) attempted to access Evidence #{EvidenceId} belonging to Citizen #{OwnerCitizenId}.",
                    citizen.Id, email, id, crimeReport.CitizenId);
                return Forbid();
            }

            // 6. Safe physical path resolution and verification via IEvidenceService
            if (string.IsNullOrWhiteSpace(evidence.FilePath) || !_evidenceService.FileExists(evidence.FilePath))
            {
                _logger.LogWarning("Physical evidence file does not exist on disk for Evidence ID #{EvidenceId} (Path: {FilePath}).",
                    id, evidence.FilePath);
                return NotFound();
            }

            var physicalPath = _evidenceService.GetPhysicalPath(evidence.FilePath);
            if (string.IsNullOrWhiteSpace(physicalPath) || !System.IO.File.Exists(physicalPath))
            {
                _logger.LogWarning("Failed to resolve valid physical path inside storage directory for Evidence ID #{EvidenceId}.", id);
                return NotFound();
            }

            // 7. Resolve strict content type based on verified file extension
            var contentType = GetContentType(physicalPath, evidence.FileType);

            // 8. Sanitize original filename for safe Content-Disposition download header
            var downloadFileName = SanitizeDownloadFileName(evidence.FileName, Path.GetExtension(physicalPath));

            _logger.LogInformation("Citizen #{CitizenId} successfully downloaded evidence #{EvidenceId}.", citizen.Id, id);

            // 9. Stream physical file securely outside wwwroot with HTTP range processing enabled
            return PhysicalFile(physicalPath, contentType, downloadFileName, enableRangeProcessing: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error occurred during evidence download for Evidence ID #{EvidenceId} (User: {Email}).", id, email ?? "Unknown");
            return StatusCode(500, "An unexpected error occurred while retrieving the evidence file.");
        }
    }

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
            ".png" => "image/png",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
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

    /// <summary>
    /// Analyzes the entered crime description and returns an advisory category
    /// suggestion as JSON. Protected by Citizen role and anti-forgery validation.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PredictCategory([FromBody] CategoryPredictionInput? input)
    {
        var description = input?.Description?.Trim();

        if (string.IsNullOrWhiteSpace(description))
        {
            return BadRequest(new
            {
                success = false,
                message = "Please enter an incident description before requesting an AI category suggestion."
            });
        }

        if (description.Length > 2000)
        {
            return BadRequest(new
            {
                success = false,
                message = "Incident description cannot exceed 2000 characters."
            });
        }

        try
        {
            var result = await _aiAnalysisService.PredictCrimeCategoryAsync(description, HttpContext.RequestAborted);

            return Json(new
            {
                success = true,
                suggestedCategory = result.SuggestedCategory,
                confidenceLevel = result.ConfidenceLevel,
                confidenceScore = result.ConfidenceScore,
                explanation = result.Explanation,
                matchedKeywords = result.ImportantKeywords,
                source = result.Source,
                isAdvisoryOnly = result.IsAdvisoryOnly,
                advisoryNotice = result.AdvisoryNotice
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error occurred while predicting crime category for citizen request.");
            return StatusCode(500, new
            {
                success = false,
                message = "Unable to generate an AI category suggestion right now. Please select a category manually."
            });
        }
    }

    public sealed class CategoryPredictionInput
    {
        public string? Description { get; set; }
    }
}