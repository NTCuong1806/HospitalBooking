using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<AppUser> _userManager;
    private readonly SignInManager<AppUser> _signInManager;
    private readonly PatientService _patientService;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public AccountController(
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager,
        PatientService patientService,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _patientService = patientService;
        _audit = audit;
        _uow = uow;
        _clock = clock;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email.Trim());
        if (user is not null && !user.IsActive)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản đã bị vô hiệu hóa.");
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            model.Email.Trim(), model.Password, model.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                return LocalRedirect(model.ReturnUrl);

            if (user is not null && await _userManager.IsInRoleAsync(user, "Admin"))
                return RedirectToAction("Index", "Specialties", new { area = "Admin" });

            return RedirectToAction("Index", "Home");
        }

        if (result.IsLockedOut)
        {
            await _audit.LogAsync(user?.Id, "LOGIN_LOCKED", nameof(AppUser), user?.Id, model.Email, HttpContext.RequestAborted);
            await _uow.SaveChangesAsync(HttpContext.RequestAborted);
            ModelState.AddModelError(string.Empty, "Tài khoản bị khóa tạm thời, vui lòng thử lại sau 15 phút.");
            return View(model);
        }

        await _audit.LogAsync(user?.Id, "LOGIN_FAILED", nameof(AppUser), user?.Id, model.Email, HttpContext.RequestAborted);
        await _uow.SaveChangesAsync(HttpContext.RequestAborted);
        ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không đúng.");
        return View(model);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        return View(new RegisterViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var email = model.Email.Trim();
        var existing = await _userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "Email này đã được sử dụng.");
            return View(model);
        }

        if (await _patientService.PhoneHasAccountAsync(model.Phone, HttpContext.RequestAborted))
        {
            ModelState.AddModelError(nameof(model.Phone), "Số điện thoại này đã được sử dụng.");
            return View(model);
        }

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = model.FullName.Trim(),
            PhoneNumber = model.Phone.Trim(),
            IsActive = true,
            CreatedAt = _clock.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            foreach (var err in createResult.Errors)
                ModelState.AddModelError(string.Empty, err.Description);
            return View(model);
        }

        await _userManager.AddToRoleAsync(user, "Patient");
        await _patientService.CreateInitialProfileAsync(user.Id, model.FullName, model.Phone, email, HttpContext.RequestAborted);
        await _signInManager.SignInAsync(user, isPersistent: false);

        TempData["Success"] = "Đăng ký tài khoản thành công! Vui lòng hoàn thiện hồ sơ để có thể đặt lịch.";
        return RedirectToAction("Profile", "Patient");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [AllowAnonymous] // phiên đã hết hạn thì bấm Đăng xuất vẫn về trang chủ, không bị chuyển tới trang đăng nhập
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        TempData["Success"] = "Bạn đã đăng xuất.";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = 403;
        return View();
    }
}
