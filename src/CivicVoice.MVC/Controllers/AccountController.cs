using CivicVoice.Web.ViewModels;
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

    public AccountController(
        SignInManager<IdentityUser> signInManager,
        UserManager<IdentityUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ILogger<AccountController> logger,
        IWebHostEnvironment environment)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _roleManager = roleManager;
        _logger = logger;
        _environment = environment;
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
            if (roles.Contains("Commissioner"))
            {
                return RedirectToAction("Dashboard", "Commissioner");
            }
            if (roles.Contains("DepartmentOfficer"))
            {
                return RedirectToAction("Dashboard", "Officer");
            }

            return RedirectToAction("Index", "Home");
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
        if (!_environment.IsDevelopment())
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

            if (role!.Equals("commissioner", StringComparison.OrdinalIgnoreCase))
                return RedirectToAction("Dashboard", "Commissioner");
            if (role.Equals("officer", StringComparison.OrdinalIgnoreCase) || role.Equals("water", StringComparison.OrdinalIgnoreCase))
                return RedirectToAction("Dashboard", "Officer");

            return RedirectToAction("Index", "Home");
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
            if (!await _roleManager.RoleExistsAsync("Citizen"))
            {
                var roleResult = await _roleManager.CreateAsync(new IdentityRole("Citizen"));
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

            var addToRoleResult = await _userManager.AddToRoleAsync(user, "Citizen");
            if (!addToRoleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in addToRoleResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                return View(vm);
            }

            await _signInManager.SignInAsync(user, isPersistent: false);

            _logger.LogInformation("New citizen account registered for {Email}.", vm.Email);
            TempData["SuccessMessage"] = $"Welcome {vm.FullName}! Your citizen account has been registered.";

            return RedirectToAction("Index", "Home");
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

}
