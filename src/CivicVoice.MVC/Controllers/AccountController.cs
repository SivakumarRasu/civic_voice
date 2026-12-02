using System.Security.Claims;
using CivicVoice.Infrastructure.Identity;
using CivicVoice.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Web.Controllers;

public class AccountController : Controller
{
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ILogger<AccountController> _logger;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public AccountController(
        SignInManager<IdentityUser> signInManager,
        UserManager<IdentityUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ILogger<AccountController> logger,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _roleManager = roleManager;
        _logger = logger;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        var user = await _userManager.FindByEmailAsync(vm.EmailOrUsername)
                   ?? await _userManager.FindByNameAsync(vm.EmailOrUsername);

        if (user == null)
        {
            ModelState.AddModelError(string.Empty, "Invalid login credentials.");
            return View(vm);
        }

        var result = await _signInManager.PasswordSignInAsync(
            user, vm.Password, vm.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            _logger.LogInformation("User {User} logged in successfully.", user.Email);

            if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl))
            {
                return Redirect(vm.ReturnUrl);
            }

            var roles = await _userManager.GetRolesAsync(user);
            return RedirectToRoleHome(roles);
        }

        ModelState.AddModelError(string.Empty, "Invalid password.");
        return View(vm);
    }

    /// <summary>
    /// Quick 1-click login action specifically designed for academic demonstration.
    /// Allows the evaluator to switch seamlessly between Citizen, Officer, and Commissioner.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QuickLogin(string? role, string? returnUrl = null)
    {
        var enabled = _configuration.GetValue<bool>("DevelopmentFeatures:EnableQuickLogin");
        if (!_environment.IsDevelopment() || !enabled)
        {
            return NotFound();
        }

        string? email = role?.ToLowerInvariant() switch
        {
            "commissioner" => "commissioner@civicvoice.local",
            "officer" => "roads_officer@civicvoice.local",
            "water" => "water_officer@civicvoice.local",
            "citizen" => "citizen@civicvoice.local",
            _ => null
        };

        if (email is null)
        {
            return NotFound();
        }

        var user = await _userManager.FindByEmailAsync(email);
        if (user != null)
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
            TempData["SuccessMessage"] = $"Logged in as demo user: {email} ({role})";

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToRoleHome(await _userManager.GetRolesAsync(user));
        }

        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel vm, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(vm);
        }

        var user = new IdentityUser { UserName = vm.Email, Email = vm.Email, EmailConfirmed = true };
        var result = await _userManager.CreateAsync(user, vm.Password);

        if (result.Succeeded)
        {
            if (!await _roleManager.RoleExistsAsync(CivicVoiceRoles.Citizen))
            {
                var roleResult = await _roleManager.CreateAsync(new IdentityRole(CivicVoiceRoles.Citizen));
                if (!roleResult.Succeeded)
                {
                    await _userManager.DeleteAsync(user);
                    foreach (var error in roleResult.Errors)
                    {
                        ModelState.AddModelError(string.Empty, error.Description);
                    }

                    return View(vm);
                }
            }

            var addToRoleResult = await _userManager.AddToRoleAsync(user, CivicVoiceRoles.Citizen);
            if (!addToRoleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in addToRoleResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                return View(vm);
            }

            var nameClaimResult = await _userManager.AddClaimAsync(
                user, new Claim(ClaimTypes.GivenName, vm.FullName.Trim()));
            if (!nameClaimResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in nameClaimResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                return View(vm);
            }

            await _signInManager.SignInAsync(user, isPersistent: false);

            _logger.LogInformation("New citizen account registered for {Email}.", vm.Email);
            TempData["SuccessMessage"] = $"Welcome {vm.FullName}! Your citizen account has been registered.";

            return RedirectToAction("Dashboard", "Citizen");
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        TempData["SuccessMessage"] = "You have been logged out.";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        return View(await BuildProfileViewModelAsync(user));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(AccountProfileViewModel vm)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            vm = await BuildProfileViewModelAsync(user, vm.DisplayName, vm.PhoneNumber);
            return View(vm);
        }

        var claims = await _userManager.GetClaimsAsync(user);
        var existingName = claims.FirstOrDefault(claim => claim.Type == ClaimTypes.GivenName);
        var nameResult = existingName is null
            ? await _userManager.AddClaimAsync(user, new Claim(ClaimTypes.GivenName, vm.DisplayName.Trim()))
            : await _userManager.ReplaceClaimAsync(
                user, existingName, new Claim(ClaimTypes.GivenName, vm.DisplayName.Trim()));
        AddIdentityErrors(nameResult);

        if (!nameResult.Succeeded)
        {
            vm = await BuildProfileViewModelAsync(user, vm.DisplayName, vm.PhoneNumber);
            return View(vm);
        }

        var phoneResult = await _userManager.SetPhoneNumberAsync(user, vm.PhoneNumber);
        AddIdentityErrors(phoneResult);
        if (!phoneResult.Succeeded)
        {
            vm = await BuildProfileViewModelAsync(user, vm.DisplayName, vm.PhoneNumber);
            return View(vm);
        }

        await _signInManager.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Your profile has been updated.";
        return RedirectToAction(nameof(Profile));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Challenge();
            }

            var profile = await BuildProfileViewModelAsync(user);
            ViewData["PasswordErrors"] = ModelState.Values
                .SelectMany(value => value.Errors)
                .Select(error => error.ErrorMessage)
                .ToArray();
            return View("Profile", profile);
        }

        var currentUser = await _userManager.GetUserAsync(User);
        if (currentUser is null)
        {
            return Challenge();
        }

        var result = await _userManager.ChangePasswordAsync(
            currentUser, vm.CurrentPassword, vm.NewPassword);
        if (!result.Succeeded)
        {
            ViewData["PasswordErrors"] = result.Errors.Select(error => error.Description).ToArray();
            return View("Profile", await BuildProfileViewModelAsync(currentUser));
        }

        await _signInManager.RefreshSignInAsync(currentUser);
        TempData["SuccessMessage"] = "Your password has been changed.";
        return RedirectToAction(nameof(Profile));
    }

    private IActionResult RedirectToRoleHome(IList<string> roles)
    {
        if (roles.Contains(CivicVoiceRoles.Commissioner))
        {
            return RedirectToAction("Dashboard", "Commissioner");
        }

        if (roles.Contains(CivicVoiceRoles.DepartmentOfficer))
        {
            return RedirectToAction("Dashboard", "Officer");
        }

        return roles.Contains(CivicVoiceRoles.Citizen)
            ? RedirectToAction("Dashboard", "Citizen")
            : RedirectToAction("Index", "Home");
    }

    private async Task<AccountProfileViewModel> BuildProfileViewModelAsync(
        IdentityUser user, string? displayName = null, string? phoneNumber = null)
    {
        var claims = await _userManager.GetClaimsAsync(user);
        var role = (await _userManager.GetRolesAsync(user)).FirstOrDefault() ?? "User";
        return new AccountProfileViewModel
        {
            DisplayName = displayName ?? claims.FirstOrDefault(claim => claim.Type == ClaimTypes.GivenName)?.Value
                ?? user.UserName
                ?? string.Empty,
            Email = user.Email ?? string.Empty,
            PhoneNumber = phoneNumber ?? user.PhoneNumber ?? string.Empty,
            Role = role
        };
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }

}
