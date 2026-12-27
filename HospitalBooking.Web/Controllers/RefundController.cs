using System.Security.Claims;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Payment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

[Authorize(Roles = "Receptionist,Admin")]
public class RefundController : Controller
{
    private readonly RefundService _refunds;
    private readonly IClock _clock;

    public RefundController(RefundService refunds, IClock clock)
    {
        _refunds = refunds;
        _clock = clock;
    }

    // ST06 / A09: Danh sách hoàn tiền
    [HttpGet]
    public async Task<IActionResult> Index(RefundStatus? status, RefundReason? reason, DateOnly? fromDate, DateOnly? toDate, int page = 1)
    {
        var paged = await _refunds.GetPagedAsync(status, reason, fromDate, toDate, page, 10, HttpContext.RequestAborted);
        var vm = new RefundIndexVM
        {
            Status = status,
            Reason = reason,
            FromDate = fromDate,
            ToDate = toDate,
            Paged = new PagedResult<RefundItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(r => new RefundItemVM
                {
                    Id = r.Id,
                    AppointmentCode = r.Appointment?.Code ?? "",
                    PatientName = r.Appointment?.Patient?.FullName ?? "",
                    PatientPhone = r.Appointment?.Patient?.Phone ?? "",
                    Amount = r.Amount,
                    Percent = r.Percent,
                    Reason = r.Reason,
                    Status = r.Status,
                    Attempts = r.Attempts,
                    LastError = r.LastError,
                    CreatedVn = _clock.ToVnTime(r.CreatedAt)
                }).ToList()
            }
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retry(int id)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var res = await _refunds.RetryAsync(id, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkManual(int id, string note)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var res = await _refunds.MarkManualRefundedAsync(id, note, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }
}
