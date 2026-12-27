using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace HospitalBooking.Web.Areas.Admin.Controllers;
[Area("Admin"), Authorize(Roles="Admin")]
public class DashboardController(ReportService reports, IClock clock) : Controller
{
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to)
    {
        var end = to ?? clock.VnToday; var start = from ?? end.AddDays(-30);
        if (start > end || end.DayNumber - start.DayNumber > 366) return BadRequest();
        ViewBag.From = start; ViewBag.To = end;
        return View(await reports.GetDashboardAsync(start, end, HttpContext.RequestAborted));
    }
}