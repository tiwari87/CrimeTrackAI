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

namespace CrimeTrackAI.Controllers;

[Authorize(Roles = "Citizen")]
public class CitizenController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly ILogger<CitizenController> _logger;

    public CitizenController(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        ILogger<CitizenController> logger)
    {
        _context = context;
        _userManager = userManager;
        _logger = logger;
    }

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
}