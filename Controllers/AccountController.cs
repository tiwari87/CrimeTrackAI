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

public class AccountController : Controller
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly ApplicationDbContext _context;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        ApplicationDbContext context,
        ILogger<AccountController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _context = context;
        _logger = logger;
    }

    // ==========================================
    // CITIZEN REGISTRATION (PRESERVED)
    // ==========================================
    [HttpGet]
    public IActionResult Register()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterCitizenViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Normalize email before duplicate check and account creation
        var normalizedEmail = model.Email.Trim();

        // Prevent duplicate email registration across Identity and Citizens tables
        var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
        var existingCitizen = await _context.Citizens.AnyAsync(c => c.Email == normalizedEmail);

        if (existingUser != null || existingCitizen)
        {
            ModelState.AddModelError("Email", "An account with this email address already exists.");
            return View(model);
        }

        // Create the ASP.NET Core Identity user with the normalized email
        var user = new IdentityUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            PhoneNumber = model.PhoneNumber?.Trim()
        };

        var identityResult = await _userManager.CreateAsync(user, model.Password);

        if (!identityResult.Succeeded)
        {
            foreach (var error in identityResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        // Assign the 'Citizen' role to the user
        var roleResult = await _userManager.AddToRoleAsync(user, "Citizen");

        if (!roleResult.Succeeded)
        {
            // Rollback: attempt to delete the created identity user and log outcome
            var deleteResult = await _userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                _logger.LogError("Rollback failed: Unable to delete Identity user {Email} after role assignment failure. Errors: {Errors}",
                    normalizedEmail, string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
            }

            foreach (var error in roleResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        // Save Citizen profile in the database
        try
        {
            var citizen = new Citizen
            {
                FullName = model.FullName.Trim(),
                Email = normalizedEmail,
                PhoneNumber = model.PhoneNumber.Trim(),
                Address = model.Address.Trim(),
                DateOfBirth = model.DateOfBirth,
                Gender = model.Gender,
                CreatedAt = DateTime.UtcNow
            };

            _context.Citizens.Add(citizen);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Citizen registration completed successfully! You can now log in.";
            return RedirectToAction("Login", "Account");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save Citizen profile record for {Email}. Initiating rollback.", normalizedEmail);

            // Rollback: attempt to delete the created identity user and log outcome
            var deleteResult = await _userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                _logger.LogError("Rollback failed: Unable to delete Identity user {Email} after profile persistence failure. Errors: {Errors}",
                    normalizedEmail, string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
            }

            ModelState.AddModelError(string.Empty, "An unexpected error occurred while saving your citizen profile. Please try again.");
            return View(model);
        }
    }

    // ==========================================
    // POLICE REGISTRATION (ADMIN ONLY)
    // ==========================================
    [Authorize(Roles = "Admin")]
    [HttpGet]
    public IActionResult RegisterPolice()
    {
        return View();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterPolice(RegisterPoliceViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedEmail = model.Email.Trim();
        var normalizedBadgeNumber = model.BadgeNumber.Trim();

        // 1. Check for duplicate email across Identity and profile tables
        var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
        var existingCitizenEmail = await _context.Citizens.AnyAsync(c => c.Email == normalizedEmail);
        var existingOfficerEmail = await _context.PoliceOfficers.AnyAsync(p => p.Email == normalizedEmail);

        if (existingUser != null || existingCitizenEmail || existingOfficerEmail)
        {
            ModelState.AddModelError(nameof(model.Email), "An account with this email address already exists.");
        }

        // 2. Check for duplicate Badge Number in the PoliceOfficers table
        var existingBadge = await _context.PoliceOfficers.AnyAsync(p => p.BadgeNumber == normalizedBadgeNumber);
        if (existingBadge)
        {
            ModelState.AddModelError(nameof(model.BadgeNumber), "A police officer with this badge number is already registered.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // 3. Create Identity user
        var user = new IdentityUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            PhoneNumber = model.PhoneNumber?.Trim()
        };

        var identityResult = await _userManager.CreateAsync(user, model.Password);

        if (!identityResult.Succeeded)
        {
            foreach (var error in identityResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        // 4. Assign the 'Police' role
        var roleResult = await _userManager.AddToRoleAsync(user, "Police");

        if (!roleResult.Succeeded)
        {
            var deleteResult = await _userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                _logger.LogError("Rollback failed: Unable to delete Identity user {Email} after 'Police' role assignment failure. Errors: {Errors}",
                    normalizedEmail, string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
            }

            foreach (var error in roleResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        // 5. Create PoliceOfficer profile inside an EF Core transaction with safe rollback
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            var officer = new PoliceOfficer
            {
                UserId = user.Id,
                FullName = model.FullName.Trim(),
                BadgeNumber = normalizedBadgeNumber,
                Rank = model.Rank.Trim(),
                PoliceStation = model.PoliceStation.Trim(),
                Email = normalizedEmail,
                PhoneNumber = model.PhoneNumber.Trim(),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            _context.PoliceOfficers.Add(officer);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            _logger.LogInformation("Admin user '{AdminUser}' created Police Officer #{OfficerId} (Badge: {BadgeNumber}, Email: {Email}).",
                User.Identity?.Name ?? "Admin", officer.Id, officer.BadgeNumber, normalizedEmail);

            TempData["SuccessMessage"] = $"Police officer account for '{officer.FullName}' (Badge: {officer.BadgeNumber}) created successfully.";
            return RedirectToAction(nameof(RegisterPolice));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();

            _logger.LogError(ex, "Failed to save PoliceOfficer profile for {Email}. Initiating Identity user rollback.", normalizedEmail);

            var deleteResult = await _userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                _logger.LogError("Rollback failed: Unable to delete Identity user {Email} after PoliceOfficer profile failure. Errors: {Errors}",
                    normalizedEmail, string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
            }

            ModelState.AddModelError(string.Empty, "An unexpected error occurred while saving the police officer profile. Please try again.");
            return View(model);
        }
    }

    // ==========================================
    // CITIZEN LOGIN (RESTRICTED TO CITIZEN ROLE)
    // ==========================================
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedEmail = model.Email.Trim();

        var result = await _signInManager.PasswordSignInAsync(
            normalizedEmail,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var user = await _userManager.FindByEmailAsync(normalizedEmail);
            if (user != null)
            {
                // Validate role before processing returnUrl: Citizen Login allows ONLY Citizen role
                var isCitizen = await _userManager.IsInRoleAsync(user, "Citizen");
                if (!isCitizen)
                {
                    // Wrong portal: sign out immediately and show descriptive error
                    await _signInManager.SignOutAsync();
                    _logger.LogWarning("Access restricted: User {Email} attempted to sign in via Citizen Login without Citizen role.", normalizedEmail);
                    ModelState.AddModelError(string.Empty, "Access restricted. This portal is only accessible to Citizen accounts.");
                    return View(model);
                }

                _logger.LogInformation("Citizen {Email} signed in successfully.", normalizedEmail);

                // Allow returnUrl redirects only when Url.IsLocalUrl is true
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                // Redirect to Citizen Dashboard
                return RedirectToAction("Dashboard", "Citizen");
            }
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "This account has been temporarily locked out due to multiple failed login attempts. Please try again later.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, "Invalid email or password.");
        return View(model);
    }

    // ==========================================
    // POLICE LOGIN (RESTRICTED TO POLICE ROLE)
    // ==========================================
    [HttpGet]
    public IActionResult PoliceLogin(string? returnUrl = null)
    {
        if (User.Identity != null && User.Identity.IsAuthenticated && User.IsInRole("Police"))
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            return RedirectToAction("Index", "Police");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PoliceLogin(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedEmail = model.Email.Trim();

        var result = await _signInManager.PasswordSignInAsync(
            normalizedEmail,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var user = await _userManager.FindByEmailAsync(normalizedEmail);
            if (user != null)
            {
                // Validate role before processing returnUrl: Police Login allows ONLY Police role
                var isPolice = await _userManager.IsInRoleAsync(user, "Police");
                if (!isPolice)
                {
                    // Wrong portal: sign out immediately and show descriptive error
                    await _signInManager.SignOutAsync();
                    _logger.LogWarning("Access restricted: User {Email} attempted to sign in via Police Login without Police role.", normalizedEmail);
                    ModelState.AddModelError(string.Empty, "Access restricted. This portal is only accessible to authorized Police personnel.");
                    return View(model);
                }

                _logger.LogInformation("Police officer {Email} signed in successfully.", normalizedEmail);

                // Check if the officer's account is active
                var officer = await _context.PoliceOfficers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.UserId == user.Id);

                if (officer != null && !officer.IsActive)
                {
                    await _signInManager.SignOutAsync();
                    _logger.LogWarning("Deactivated officer {Email} attempted to sign in. Session terminated.", normalizedEmail);
                    ModelState.AddModelError(string.Empty, "Your police account has been deactivated by an administrator. Please contact your supervisor.");
                    return View(model);
                }

                // Allow returnUrl redirects only when Url.IsLocalUrl is true
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                // Redirect directly to the Police Dashboard
                return RedirectToAction("Index", "Police");
            }
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "This account has been temporarily locked out due to multiple failed login attempts. Please try again later.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, "Invalid official email or password.");
        return View(model);
    }

    // ==========================================
    // ADMIN LOGIN (RESTRICTED TO ADMIN ROLE)
    // ==========================================
    [HttpGet]
    public IActionResult AdminLogin(string? returnUrl = null)
    {
        if (User.Identity != null && User.Identity.IsAuthenticated && User.IsInRole("Admin"))
        {
            return RedirectToAction("Index", "Admin");
        }

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdminLogin(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedEmail = model.Email.Trim();

        var result = await _signInManager.PasswordSignInAsync(
            normalizedEmail,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var user = await _userManager.FindByEmailAsync(normalizedEmail);
            if (user != null)
            {
                // Validate role: Admin Login allows ONLY Admin role
                var isAdmin = await _userManager.IsInRoleAsync(user, "Admin");
                if (!isAdmin)
                {
                    // Wrong portal: sign out immediately and show descriptive error
                    await _signInManager.SignOutAsync();
                    _logger.LogWarning("Access restricted: User {Email} attempted to sign in via Admin Login without Admin role.", normalizedEmail);
                    ModelState.AddModelError(string.Empty, "Access restricted. This portal is only accessible to system Administrators.");
                    return View(model);
                }

                _logger.LogInformation("Administrator {Email} signed in successfully.", normalizedEmail);

                // Always redirect to Admin Dashboard — no returnUrl handling for Admin
                return RedirectToAction("Index", "Admin");
            }
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "This account has been temporarily locked out due to multiple failed login attempts. Please try again later.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, "Invalid administrator email or password.");
        return View(model);
    }

    // ==========================================
    // LOGOUT (PRESERVED)
    // ==========================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }
}