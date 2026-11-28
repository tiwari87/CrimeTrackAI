using System;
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
public class CitizenController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IAiAnalysisService _aiAnalysisService;
    private readonly ILogger<CitizenController> _logger;

    public CitizenController(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        IAiAnalysisService aiAnalysisService,
        ILogger<CitizenController> logger)
    {
        _context = context;
        _userManager = userManager;
        _aiAnalysisService = aiAnalysisService;
        _logger = logger;
    }

    // ==========================================
    // CITIZEN DASHBOARD
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Dashboard()
    {
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Citizen identity or email could not be resolved.");
            return RedirectToAction("Login", "Account");
        }

        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Index", "Home");
        }

        var totalReports = await _context.CrimeReports
            .AsNoTracking()
            .CountAsync(r => r.CitizenId == citizen.Id);

        var pendingComplaints = await _context.CrimeReports
            .AsNoTracking()
            .CountAsync(r => r.CitizenId == citizen.Id && r.Status != "Case Closed");

        var resolvedComplaints = await _context.CrimeReports
            .AsNoTracking()
            .CountAsync(r => r.CitizenId == citizen.Id && r.Status == "Case Closed");

        ViewBag.CitizenName = citizen.FullName;
        ViewBag.TotalReports = totalReports;
        ViewBag.PendingComplaints = pendingComplaints;
        ViewBag.ResolvedComplaints = resolvedComplaints;

        return View(citizen);
    }

    // ==========================================
    // MY COMPLAINTS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> MyComplaints()
    {
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Citizen identity or email could not be resolved.");
            return RedirectToAction("Login", "Account");
        }

        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Dashboard");
        }

        // Eagerly load related Evidences while preserving ownership filtering and ordering
        var complaints = await _context.CrimeReports
            .Include(r => r.Evidences)
            .AsNoTracking()
            .Where(r => r.CitizenId == citizen.Id)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        return View(complaints);
    }

    // ==========================================
    // TRACK COMPLAINT
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Track(string? id = null)
    {
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Citizen identity or email could not be resolved.");
            return RedirectToAction("Login", "Account");
        }

        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Dashboard");
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return View((CrimeReport?)null);
        }

        var cleanId = id.Trim();

        if (cleanId.StartsWith("#", StringComparison.OrdinalIgnoreCase))
        {
            cleanId = cleanId.Substring(1).Trim();
        }

        if (cleanId.StartsWith("CR-", StringComparison.OrdinalIgnoreCase))
        {
            cleanId = cleanId.Substring(3).Trim();
        }
        else if (cleanId.StartsWith("CR", StringComparison.OrdinalIgnoreCase))
        {
            cleanId = cleanId.Substring(2).Trim();
        }

        if (!int.TryParse(cleanId, out int numericId) || numericId <= 0)
        {
            ViewBag.SearchError = "Invalid Complaint ID. Enter a valid ID such as #CR-00001.";
            ViewBag.SearchedId = id;
            return View((CrimeReport?)null);
        }

        var complaint = await _context.CrimeReports
            .AsNoTracking()
            .FirstOrDefaultAsync(r =>
                r.Id == numericId &&
                r.CitizenId == citizen.Id);

        if (complaint == null)
        {
            ViewBag.SearchError = $"No complaint found with ID '{id}' under your citizen account.";
            ViewBag.SearchedId = id;
            return View((CrimeReport?)null);
        }

        ViewBag.SearchedId = id;
        return View(complaint);
    }

    // ==========================================
    // CYBER FRAUD — REPORT FORM (GET)
    // ==========================================

    /// <summary>
    /// Displays the cyber fraud reporting form for the authenticated Citizen.
    /// </summary>
    [HttpGet]
    public IActionResult ReportCyberFraud()
    {
        return View();
    }

    // ==========================================
    // CYBER FRAUD — REPORT FORM (POST)
    // ==========================================

    /// <summary>
    /// Submits a new cyber fraud report. The citizen identity, complaint number,
    /// victim name, and status are all set server-side — never trusted from the form.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportCyberFraud(CyberFraudReport model)
    {
        // 1. Resolve authenticated Citizen
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Citizen identity could not be resolved during cyber fraud submission.");
            return RedirectToAction("Login", "Account");
        }

        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Dashboard");
        }

        // 2. Server-side overrides — never trust client-submitted values
        model.VictimName = citizen.FullName;
        model.Status = "Reported";

        // 3. Generate unique complaint number server-side
        var lastId = await _context.CyberFraudReports
            .AsNoTracking()
            .OrderByDescending(r => r.Id)
            .Select(r => r.Id)
            .FirstOrDefaultAsync();

        model.ComplaintNumber = $"CFR-{(lastId + 1):D5}";

        // 4. Clear validation errors for server-set fields
        ModelState.Remove(nameof(model.ComplaintNumber));
        ModelState.Remove(nameof(model.VictimName));
        ModelState.Remove(nameof(model.Status));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // 5. Reset Id to 0 to ensure EF generates it
        model.Id = 0;
        model.ReportedAt = DateTime.Now;

        _context.CyberFraudReports.Add(model);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Citizen {Email} submitted Cyber Fraud Report {ComplaintNumber} (Type: {FraudType}, Amount: {Amount}).",
            email, model.ComplaintNumber, model.FraudType, model.AmountLost);

        TempData["SuccessMessage"] = $"Cyber fraud report {model.ComplaintNumber} has been submitted successfully.";
        return RedirectToAction(nameof(MyCyberFraudReports));
    }

    // ==========================================
    // CYBER FRAUD — MY REPORTS LIST
    // ==========================================

    /// <summary>
    /// Displays only the cyber fraud reports filed by the authenticated citizen,
    /// identified by matching VictimName to the citizen's FullName.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MyCyberFraudReports()
    {
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Citizen identity could not be resolved.");
            return RedirectToAction("Login", "Account");
        }

        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Dashboard");
        }

        var reports = await _context.CyberFraudReports
            .AsNoTracking()
            .Where(r => r.VictimName == citizen.FullName)
            .OrderByDescending(r => r.ReportedAt)
            .ToListAsync();

        ViewBag.CitizenName = citizen.FullName;

        return View(reports);
    }

    // ==========================================
    // FAKE / SUSPICIOUS CALL DETECTOR (GET)
    // ==========================================

    /// <summary>
    /// Displays the manual Fake / Suspicious Call Analyzer and Reporting page.
    /// </summary>
    [HttpGet]
    public IActionResult FakeCallDetector()
    {
        return View(new FakeCallDetectorViewModel());
    }

    // ==========================================
    // FAKE CALL AI ANALYSIS (AJAX POST)
    // ==========================================

    /// <summary>
    /// Evaluates user-submitted suspicious call details using IAiAnalysisService.
    /// Does not accept or transmit caller phone numbers or citizen PII to Gemini.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnalyzeFakeCall([FromBody] FakeCallDetectorViewModel? input)
    {
        var callSummary = input?.CallSummary?.Trim();

        if (string.IsNullOrWhiteSpace(callSummary))
        {
            return BadRequest(new
            {
                success = false,
                message = "Please enter a call description or transcript before requesting AI analysis."
            });
        }

        if (callSummary.Length > 2000)
        {
            return BadRequest(new
            {
                success = false,
                message = "Call description cannot exceed 2000 characters."
            });
        }

        var claimedIdentity = input?.ClaimedIdentity?.Trim();
        var demandedAction = input?.DemandedAction?.Trim();

        if (!string.IsNullOrEmpty(claimedIdentity) && claimedIdentity.Length > 100)
        {
            claimedIdentity = claimedIdentity.Substring(0, 100);
        }

        if (!string.IsNullOrEmpty(demandedAction) && demandedAction.Length > 150)
        {
            demandedAction = demandedAction.Substring(0, 150);
        }

        try
        {
            // Intentionally omit CallerNumber and any Citizen PII from AI request
            var aiRequest = new SuspiciousCallAnalysisRequest
            {
                ClaimedIdentity = claimedIdentity,
                DemandedAction = demandedAction,
                CallSummary = callSummary
            };

            var result = await _aiAnalysisService.AnalyzeSuspiciousCallAsync(aiRequest, HttpContext.RequestAborted);

            return Json(new
            {
                success = true,
                riskScore = result.RiskScore,
                riskLevel = result.RiskLevel,
                explanation = result.Explanation,
                redFlagsDetected = result.RedFlagsDetected,
                importantKeywords = result.ImportantKeywords,
                safetyGuidance = result.SafetyGuidance,
                shouldRecommendReporting = result.ShouldRecommendReporting,
                source = result.Source,
                isAdvisoryOnly = result.IsAdvisoryOnly,
                advisoryNotice = result.AdvisoryNotice
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error occurred while analyzing suspicious call details.");
            return StatusCode(500, new
            {
                success = false,
                message = "Unable to complete AI call analysis right now. Please try again or submit your report directly."
            });
        }
    }

    // ==========================================
    // SUBMIT FAKE CALL REPORT (POST)
    // ==========================================

    /// <summary>
    /// Saves a suspicious/fake call report into the existing CyberFraudReports table.
    /// Victim identity, complaint number, fraud type, status, and AI risk summary are
    /// generated strictly on the server.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitFakeCallReport(FakeCallDetectorViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        var email = user?.Email ?? User.Identity?.Name;

        if (string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("Citizen identity could not be resolved during fake call report submission.");
            return RedirectToAction("Login", "Account");
        }

        var citizen = await _context.Citizens
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Email == email);

        if (citizen == null)
        {
            TempData["ErrorMessage"] = "Citizen profile not found. Please contact administrative support.";
            return RedirectToAction("Dashboard");
        }

        if (!ModelState.IsValid)
        {
            return View("FakeCallDetector", model);
        }

        // Re-compute AI risk summary server-side (never trust client-submitted AI scores)
        var aiRequest = new SuspiciousCallAnalysisRequest
        {
            ClaimedIdentity = model.ClaimedIdentity.Trim(),
            DemandedAction = model.DemandedAction.Trim(),
            CallSummary = model.CallSummary.Trim()
        };

        var aiResult = await _aiAnalysisService.AnalyzeSuspiciousCallAsync(aiRequest, HttpContext.RequestAborted);

        var lastId = await _context.CyberFraudReports
            .AsNoTracking()
            .OrderByDescending(r => r.Id)
            .Select(r => r.Id)
            .FirstOrDefaultAsync();

        var complaintNumber = $"CFR-{(lastId + 1):D5}";

        var callerPart = string.IsNullOrWhiteSpace(model.CallerNumber)
            ? "Not provided"
            : model.CallerNumber.Trim();

        var suspectDetailsBuilder =
            $"Caller Number: {callerPart} | " +
            $"Impersonated: {model.ClaimedIdentity.Trim()} | " +
            $"Demanded: {model.DemandedAction.Trim()} | " +
            $"AI Risk (Advisory): {aiResult.RiskLevel} ({aiResult.RiskScore}/100, {aiResult.Source}) | " +
            $"Summary: {model.CallSummary.Trim()}";

        // Respect CyberFraudReport.SuspectDetails [StringLength(1000)] constraint
        var suspectDetails = suspectDetailsBuilder.Length > 1000
            ? suspectDetailsBuilder.Substring(0, 997) + "..."
            : suspectDetailsBuilder;

        var report = new CyberFraudReport
        {
            ComplaintNumber = complaintNumber,
            VictimName = citizen.FullName,
            FraudType = "Fake / Scam Call",
            AmountLost = model.AmountLost ?? 0m,
            SuspectDetails = suspectDetails,
            Status = "Reported",
            ReportedAt = DateTime.Now
        };

        _context.CyberFraudReports.Add(report);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Citizen {Email} submitted Fake Call Report {ComplaintNumber} (AI Risk: {RiskLevel} {RiskScore}/100).",
            email, report.ComplaintNumber, aiResult.RiskLevel, aiResult.RiskScore);

        TempData["SuccessMessage"] =
            $"Fake call report {report.ComplaintNumber} has been submitted successfully.";
        return RedirectToAction(nameof(MyCyberFraudReports));
    }
}
