using System.Security.Claims;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace HospitalBooking.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin")]
public class UsersController(UserManager<AppUser> users, IAuditLog audit, IUnitOfWork uow, IClock clock) : Controller
{
    public static readonly string[] AllRoles = ["Admin", "Receptionist", "Doctor", "Patient"];
    private static readonly string[] InternalRoles = ["Admin", "Receptionist", "Doctor"];

    public async Task<IActionResult> Index()
    {
        var list = await users.Users.OrderBy(u => u.Email).Take(200).ToListAsync();
        var rows = new List<UserRowVM>();
        foreach (var u in list)
        {
            var roles = await users.GetRolesAsync(u);
            rows.Add(new UserRowVM { Id = u.Id, FullName = u.FullName, Email = u.Email ?? "", IsActive = u.IsActive, Role = roles.FirstOrDefault() ?? "" });
        }
        ViewBag.Roles = AllRoles;
        return View(rows);
    }

    [HttpGet]
    public IActionResult Create() { ViewBag.Roles = InternalRoles; return View(new UserCreateVM()); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserCreateVM model)
    {
        ViewBag.Roles = InternalRoles;
        if (!InternalRoles.Contains(model.Role)) ModelState.AddModelError(nameof(model.Role), "Chỉ tạo tài khoản nội bộ (Admin, Receptionist, Doctor).");
        if (!ModelState.IsValid) return View(model);

        var email = model.Email.Trim();
        if (await users.FindByEmailAsync(email) is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "Email này đã được sử dụng.");
            return View(model);
        }
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, FullName = model.FullName.Trim(), IsActive = true, CreatedAt = clock.UtcNow };
        var result = await users.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View(model);
        }
        await users.AddToRoleAsync(user, model.Role);
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), "USER_CREATED", nameof(AppUser), user.Id, model.Role, HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted);
        TempData["Success"] = "Đã tạo tài khoản nội bộ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string id, string role)
    {
        var user = await users.FindByIdAsync(id); if (user is null) return NotFound();
        if (!AllRoles.Contains(role)) return BadRequest("Vai trò không hợp lệ.");
        if (id == User.FindFirstValue(ClaimTypes.NameIdentifier)) { TempData["Error"] = "Không thể đổi vai trò của tài khoản đang sử dụng."; return RedirectToAction(nameof(Index)); }
        var current = await users.GetRolesAsync(user);
        if (current.Contains(role) && current.Count == 1) return RedirectToAction(nameof(Index));
        await users.RemoveFromRolesAsync(user, current);
        await users.AddToRoleAsync(user, role);
        await users.UpdateSecurityStampAsync(user);
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), "USER_ROLE_CHANGED", nameof(AppUser), id, $"{string.Join(",", current)}->{role}", HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted);
        TempData["Success"] = "Đã đổi vai trò.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(string id, bool active)
    {
        var user = await users.FindByIdAsync(id); if (user is null) return NotFound();
        if (id == User.FindFirstValue(ClaimTypes.NameIdentifier) && !active) return BadRequest("Không thể khóa tài khoản đang sử dụng.");
        user.IsActive = active; var result = await users.UpdateAsync(user);
        if (!result.Succeeded) { TempData["Error"] = string.Join("; ", result.Errors.Select(e => e.Description)); return RedirectToAction(nameof(Index)); }
        await users.UpdateSecurityStampAsync(user);
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), active ? "USER_ENABLED" : "USER_DISABLED", nameof(AppUser), id, null, HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted); return RedirectToAction(nameof(Index));
    }
}
