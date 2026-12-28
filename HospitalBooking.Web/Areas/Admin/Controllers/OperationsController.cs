using System.Security.Claims;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace HospitalBooking.Web.Areas.Admin.Controllers;
[Area("Admin"), Authorize(Roles="Admin")]
public class OperationsController(IOutbox outbox, IAuditLog audit, IUnitOfWork uow, IClock clock, SimulationSettings simulation) : Controller
{
    public async Task<IActionResult> Outbox(OutboxStatus? status, OutboxType? type, int page = 1)
    {
        ViewBag.Status = status; ViewBag.Type = type;
        return View(await outbox.GetPagedAsync(status, type, Math.Max(1, page), 50, HttpContext.RequestAborted));
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Retry(long id)
    {
        var message = await outbox.GetByIdAsync(id, HttpContext.RequestAborted); if (message is null) return NotFound();
        if (message.Status != OutboxStatus.FAILED) return BadRequest();
        message.Status = OutboxStatus.PENDING; message.Attempts = 0; message.NextAttemptAt = clock.UtcNow; message.LastError = null;
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), "OUTBOX_RETRY", nameof(OutboxMessage), id.ToString(), null, HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted); return RedirectToAction(nameof(Outbox));
    }
    /// <summary>Tra cứu nhật ký; ngày lọc tính theo giờ Việt Nam, gồm cả ngày bắt đầu và ngày kết thúc.</summary>
    public async Task<IActionResult> Audit(string? user, string? actionName, string? entityType, DateOnly? fromDate, DateOnly? toDate, int page = 1)
    {
        ViewBag.User = user; ViewBag.ActionName = actionName; ViewBag.EntityType = entityType; ViewBag.FromDate = fromDate; ViewBag.ToDate = toDate;
        DateTime? fromUtc = fromDate.HasValue ? clock.FromVnTime(fromDate.Value.ToDateTime(TimeOnly.MinValue)) : null;
        DateTime? toUtc = toDate.HasValue ? clock.FromVnTime(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue)).AddTicks(-1) : null;
        return View(await audit.GetPagedAsync(user, actionName, entityType, fromUtc, toUtc, Math.Max(1, page), 50, HttpContext.RequestAborted));
    }
    public IActionResult Simulation() { ViewBag.His = simulation.HisMode ?? "None"; ViewBag.Sms = simulation.SmsMode ?? "None"; ViewBag.Payment = simulation.PaymentMode ?? "None"; return View(); }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Simulation(string his, string sms, string payment)
    {
        if (!new[]{"None","Error","Timeout"}.Contains(his) || !new[]{"None","Error","Timeout"}.Contains(sms) || !new[]{"None","Error","Timeout","DuplicateCallback","RefundError"}.Contains(payment)) return BadRequest();
        simulation.HisMode = his; simulation.SmsMode = sms; simulation.PaymentMode = payment;
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), "SIMULATION_CHANGED", null, null, $"HIS={his};SMS={sms};Payment={payment}", HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted); return RedirectToAction(nameof(Simulation));
    }
}