using System.Security.Claims;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
namespace HospitalBooking.Web.Controllers;
[AllowAnonymous]
public class KioskController(CatalogService catalog, BookingService booking, SignInManager<AppUser> signIn) : Controller
{
    public async Task<IActionResult> Index()
    {
        Response.Cookies.Append("HospitalBooking.Kiosk", "1", new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, IsEssential = true });
        return View(await catalog.GetActiveSpecialtiesAsync(HttpContext.RequestAborted));
    }
    public async Task<IActionResult> Doctors(int specialtyId) => View(await catalog.GetActiveDoctorsAsync(specialtyId, HttpContext.RequestAborted));
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset()
    {
        // Phiên bị bỏ dở: nhả khung giờ đang giữ từ kiosk trước khi đăng xuất
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId)
            await booking.ReleaseKioskHoldsAsync(userId, HttpContext.RequestAborted);
        await signIn.SignOutAsync(); TempData.Clear(); Response.Cookies.Delete("HospitalBooking.Kiosk");
        return RedirectToAction(nameof(Index));
    }
}