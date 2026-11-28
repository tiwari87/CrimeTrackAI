using System;
using System.Collections.Generic;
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

[Authorize(Roles = "Police")]
public class PoliceController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly ILogger<PoliceController> _logger;
    private readonly IEvidenceService _evidenceService;
    private readonly IAiAnalysisService _aiAnalysisService;

    public PoliceController(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        ILogger<PoliceController> logger,
        IEvidenceService evidenceService,
        IAiAnalysisService aiAnalysisService)
    {
        _context = context;
        _userManager = userManager;
        _signInManager = signInManager;
        _logger = logger;
        _evidenceService = evidenceService;
        _aiAnalysisService = aiAnalysisService;
    }

    /// <summary>
    /// Displays the Police Dashboard showing telemetry metrics and complaints
    /// assigned strictly to the authenticated Police Officer.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        // 1. Resolve currently authenticated Identity user
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            _logger.LogWarning("Authenticated police identity could not be resolved.");
            return RedirectToAction("PoliceLogin", "Account");
        }

        // 2. Identify the PoliceOfficer profile linked via Identity User ID
        var officer = await _context.PoliceOfficers
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == user.Id);

        if (officer == null)
        {
            _logger.LogWarning("Police officer profile not found for Identity User ID: {UserId}", user.Id);
            TempData["ErrorMessage"] = "Police officer profile not found. Please contact an administrator.";
            return RedirectToAction("Index", "Home");
        }

        // 2b. Block inactive officers from accessing the Police Dashboard
        if (!officer.IsActive)
        {
            await _signInManager.SignOutAsync();
            _logger.LogWarning("Inactive officer {BadgeNumber} attempted to access Police Dashboard. Session terminated.", officer.BadgeNumber);
            TempData["ErrorMessage"] = "Your police account has been deactivated. Please contact an administrator.";
            return RedirectToAction("PoliceLogin", "Account");
        }

        // 3. Eagerly load complaints assigned ONLY to this officer, including Citizen and Evidences
        var assignedComplaints = await _context.CrimeReports
            .Include(r => r.Citizen)
            .Include(r => r.Evidences)
            .AsNoTracking()
            .Where(r => r.AssignedPoliceOfficerId == officer.Id)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        // 4. Calculate operational metrics for the dashboard
        var totalAssigned = assignedComplaints.Count;

        var resolvedComplaints = assignedComplaints.Count(r =>
            string.Equals(r.Status, "Case Closed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "Resolved", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "Closed", StringComparison.OrdinalIgnoreCase));

        var underInvestigationComplaints = assignedComplaints.Count(r =>
            string.Equals(r.Status, "Investigation in Progress", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "Under Investigation", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "In Progress", StringComparison.OrdinalIgnoreCase));

        var pendingComplaints = assignedComplaints.Count(r =>
            string.Equals(r.Status, "Complaint Received", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "Assigned to Officer", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "Under Review", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r.Status, "Pending", StringComparison.OrdinalIgnoreCase) ||
            (!string.Equals(r.Status, "Case Closed", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(r.Status, "Resolved", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(r.Status, "Closed", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(r.Status, "Investigation in Progress", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(r.Status, "Under Investigation", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(r.Status, "In Progress", StringComparison.OrdinalIgnoreCase)));

        // 5. Expose metrics and officer profile data to the View
        ViewBag.Officer = officer;
        ViewBag.OfficerName = officer.FullName;
        ViewBag.BadgeNumber = officer.BadgeNumber;
        ViewBag.Rank = officer.Rank;
        ViewBag.PoliceStation = officer.PoliceStation;

        ViewBag.TotalAssigned = totalAssigned;
        ViewBag.PendingComplaints = pendingComplaints;
        ViewBag.UnderInvestigationComplaints = underInvestigationComplaints;
        ViewBag.ResolvedComplaints = resolvedComplaints;

        _logger.LogInformation("Loaded Police Dashboard for Officer {BadgeNumber} ({OfficerId}). Total assigned cases: {Count}",
            officer.BadgeNumber, officer.Id, totalAssigned);

        return View(assignedComplaints);
    }

    /// <summary>
    /// Displays the detailed case dossier for a specific complaint assigned strictly to the authenticated officer.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        if (id <= 0)
        {
            return NotFound();
        }

        // 1. Resolve currently authenticated Identity user
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            _logger.LogWarning("Authenticated police identity could not be resolved during Details view request.");
            return NotFound();
        }

        // 2. Identify the PoliceOfficer profile linked via Identity User ID
        var officer = await _context.PoliceOfficers
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == user.Id);

        if (officer == null)
        {
            _logger.LogWarning("Police officer profile not found for Identity User ID: {UserId}", user.Id);
            return NotFound();
        }

        // 2b. Block inactive officers
        if (!officer.IsActive)
        {
            _logger.LogWarning("Inactive officer {BadgeNumber} attempted to access complaint details.", officer.BadgeNumber);
            return Forbid();
        }

        // 3. Eagerly load the CrimeReport with Citizen and Evidences
        var complaint = await _context.CrimeReports
            .Include(r => r.Citizen)
            .Include(r => r.Evidences)
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id);

        if (complaint == null)
        {
            _logger.LogWarning("Complaint #{ComplaintId} was not found.", id);
            return NotFound();
        }

        // 4. Verify that the complaint is assigned strictly to this officer
        if (complaint.AssignedPoliceOfficerId != officer.Id)
        {
            _logger.LogWarning("Access denied: Officer #{OfficerId} attempted to access Complaint #{ComplaintId} assigned to Officer ID {AssignedId}.",
                officer.Id, id, complaint.AssignedPoliceOfficerId);
            return NotFound();
        }

        // 5. Expose officer context to the view
        ViewBag.Officer = officer;
        ViewBag.OfficerName = officer.FullName;
        ViewBag.BadgeNumber = officer.BadgeNumber;
        ViewBag.Rank = officer.Rank;
        ViewBag.PoliceStation = officer.PoliceStation;

        _logger.LogInformation("Officer {BadgeNumber} viewed details for Complaint #{ComplaintId}.", officer.BadgeNumber, id);

        return View(complaint);
    }

    /// <summary>
    /// Allowed status values for police status updates. Must match exactly the strings used
    /// throughout the project (PoliceController metrics, Track.cshtml progression, badge views).
    /// </summary>
    private static readonly HashSet<string> AllowedStatuses = new(StringComparer.Ordinal)
    {
        "Complaint Received",
        "Under Review",
        "Assigned to Officer",
        "Investigation in Progress",
        "Case Closed"
    };

    /// <summary>
    /// Updates the status of a complaint that is strictly assigned to the authenticated
    /// Police Officer. Rejects any status value not in the canonical allowed set.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int id, string status)
    {
        // 1. Guard invalid complaint ID
        if (id <= 0)
        {
            return NotFound();
        }

        // 2. Validate status value against allowlist before touching the database
        if (string.IsNullOrWhiteSpace(status) || !AllowedStatuses.Contains(status))
        {
            _logger.LogWarning("Invalid status value '{Status}' submitted for Complaint #{ComplaintId}. Rejected without saving.", status, id);
            TempData["ErrorMessage"] = "Invalid status value. Please select a valid status from the list.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // 3. Resolve authenticated Identity user
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            _logger.LogWarning("Authenticated police identity could not be resolved during status update for Complaint #{ComplaintId}.", id);
            return RedirectToAction("PoliceLogin", "Account");
        }

        // 4. Identify the PoliceOfficer profile
        var officer = await _context.PoliceOfficers
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == user.Id);

        if (officer == null)
        {
            _logger.LogWarning("Police officer profile not found for Identity User ID: {UserId} during status update.", user.Id);
            return Forbid();
        }

        // 4b. Block inactive officers
        if (!officer.IsActive)
        {
            _logger.LogWarning("Inactive officer {BadgeNumber} attempted to update complaint status.", officer.BadgeNumber);
            return Forbid();
        }

        // 5. Load the CrimeReport as a TRACKED entity (no AsNoTracking) so EF can persist changes
        var complaint = await _context.CrimeReports
            .FirstOrDefaultAsync(r => r.Id == id);

        if (complaint == null)
        {
            _logger.LogWarning("Complaint #{ComplaintId} was not found during status update.", id);
            return NotFound();
        }

        // 6. Assignment verification — prevent an officer from updating another officer's complaint
        if (complaint.AssignedPoliceOfficerId != officer.Id)
        {
            _logger.LogWarning(
                "Access denied: Officer #{OfficerId} attempted to update status of Complaint #{ComplaintId} assigned to Officer ID {AssignedId}.",
                officer.Id, id, complaint.AssignedPoliceOfficerId);
            return NotFound();
        }

        // 7. Persist the status update
        var previousStatus = complaint.Status;
        complaint.Status = status;

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Officer {BadgeNumber} (#{OfficerId}) updated status of Complaint #{ComplaintId} from '{PreviousStatus}' to '{NewStatus}'.",
            officer.BadgeNumber, officer.Id, id, previousStatus, status);

        TempData["SuccessMessage"] = $"Case status successfully updated to \"{status}\".";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Streams an evidence file to the authenticated Police Officer, verifying that the
    /// evidence belongs to a complaint that is strictly assigned to that officer.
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
            // 1. Resolve authenticated Identity user
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                _logger.LogWarning("Authenticated police identity could not be resolved during evidence download.");
                return RedirectToAction("PoliceLogin", "Account");
            }

            // 2. Identify the PoliceOfficer profile
            var officer = await _context.PoliceOfficers
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == user.Id);

            if (officer == null)
            {
                _logger.LogWarning("Police officer profile not found for Identity User ID: {UserId} during evidence download.", user.Id);
                return Forbid();
            }

            // 2b. Block inactive officers
            if (!officer.IsActive)
            {
                _logger.LogWarning("Inactive officer {BadgeNumber} attempted to download evidence.", officer.BadgeNumber);
                return Forbid();
            }

            // 3. Fetch Evidence record with its CrimeReport
            var evidence = await _context.Evidences
                .Include(e => e.CrimeReport)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id);

            if (evidence == null)
            {
                _logger.LogWarning("Evidence with ID {EvidenceId} was not found.", id);
                return NotFound();
            }

            // 4. Fallback CrimeReport load if navigation property was not populated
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

            // 5. Officer assignment verification — ensure this officer owns the complaint
            if (crimeReport.AssignedPoliceOfficerId != officer.Id)
            {
                _logger.LogWarning(
                    "Access denied: Officer #{OfficerId} attempted to download Evidence #{EvidenceId} from Complaint #{ReportId} not assigned to them.",
                    officer.Id, id, crimeReport.Id);
                return Forbid();
            }

            // 6. Physical file verification via IEvidenceService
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

            // 7. Content type resolution
            var contentType = GetContentType(physicalPath, evidence.FileType);

            // 8. Safe download filename
            var downloadFileName = SanitizeDownloadFileName(evidence.FileName, Path.GetExtension(physicalPath));

            _logger.LogInformation(
                "Officer #{OfficerId} ({BadgeNumber}) successfully downloaded Evidence #{EvidenceId} from Complaint #{ReportId}.",
                officer.Id, officer.BadgeNumber, id, crimeReport.Id);

            // 9. Stream file securely outside wwwroot with HTTP range processing enabled
            return PhysicalFile(physicalPath, contentType, downloadFileName, enableRangeProcessing: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error occurred during evidence download for Evidence ID #{EvidenceId}.", id);
            return StatusCode(500, "An unexpected error occurred while retrieving the evidence file.");
        }
    }

    // ── Private helpers (mirrors CrimeReportController implementations) ────────────────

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
    // AI DESCRIPTION ANALYSIS (AJAX POST)
    // ==========================================

    /// <summary>
    /// Performs AI-assisted preliminary analysis of a complaint's description for the
    /// currently logged-in, active Police Officer assigned strictly to that complaint.
    /// Does not transmit citizen PII and does not modify any complaint records.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnalyzeCrimeDescription(int id)
    {
        if (id <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid complaint ID." });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            _logger.LogWarning("Authenticated police identity could not be resolved during AI description analysis.");
            return Unauthorized(new { success = false, message = "Authentication required. Please sign in again." });
        }

        var officer = await _context.PoliceOfficers
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == user.Id);

        if (officer == null)
        {
            _logger.LogWarning("Police officer profile not found for Identity User ID: {UserId} during AI analysis.", user.Id);
            return StatusCode(403, new { success = false, message = "Police officer profile not found." });
        }

        if (!officer.IsActive)
        {
            _logger.LogWarning("Inactive officer {BadgeNumber} attempted to run AI analysis on Complaint #{ComplaintId}.", officer.BadgeNumber, id);
            return StatusCode(403, new { success = false, message = "Your police account is deactivated and cannot perform case analysis." });
        }

        // Load only the CrimeReport without Citizen PII
        var complaint = await _context.CrimeReports
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id);

        if (complaint == null)
        {
            _logger.LogWarning("Complaint #{ComplaintId} was not found during AI analysis.", id);
            return NotFound(new { success = false, message = "Complaint not found." });
        }

        if (complaint.AssignedPoliceOfficerId != officer.Id)
        {
            _logger.LogWarning(
                "Access denied: Officer #{OfficerId} attempted AI analysis on Complaint #{ComplaintId} assigned to Officer ID {AssignedId}.",
                officer.Id, id, complaint.AssignedPoliceOfficerId);
            return StatusCode(403, new { success = false, message = "Access denied. You are not assigned to this complaint." });
        }

        var description = complaint.Description?.Trim();
        if (string.IsNullOrWhiteSpace(description))
        {
            return BadRequest(new { success = false, message = "This complaint has no description available to analyze." });
        }

        if (description.Length > 2000)
        {
            description = description.Substring(0, 2000);
        }

        try
        {
            var result = await _aiAnalysisService.AnalyzeCrimeDescriptionAsync(
                description,
                complaint.CrimeType,
                HttpContext.RequestAborted);

            _logger.LogInformation(
                "Officer {BadgeNumber} (#{OfficerId}) ran AI description analysis on Complaint #{ComplaintId} via {Source}.",
                officer.BadgeNumber, officer.Id, id, result.Source);

            return Json(new
            {
                success = true,
                suggestedCategory = result.SuggestedCategory,
                urgencyLevel = result.UrgencyLevel,
                explanation = result.Explanation,
                preliminaryObservations = result.KeyObservations,
                importantKeywords = result.ImportantKeywords,
                suggestedInvestigationFocus = result.SuggestedNextSteps,
                source = result.Source,
                isAdvisoryOnly = result.IsAdvisoryOnly,
                advisoryNotice = result.AdvisoryNotice
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error during AI description analysis for Complaint #{ComplaintId}.", id);
            return StatusCode(500, new
            {
                success = false,
                message = "Unable to complete AI description analysis right now. Please try again later."
            });
        }
    }
}