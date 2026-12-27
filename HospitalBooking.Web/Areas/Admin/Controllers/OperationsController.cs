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
    public async Task<IActionResult> Outbox(int page = 1) => View(await outbox.GetPagedAsync(null,null,Math.Max(1,page),50,HttpContext.RequestAborted));
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Retry(long id)
    {
        var message = await outbox.GetByIdAsync(id, HttpContext.RequestAborted); if (message is null) return NotFound();
        if (message.Status != OutboxStatus.FAILED) return BadRequest();
        message.Status = OutboxStatus.PENDING; message.Attempts = 0; message.NextAttemptAt = clock.UtcNow; message.LastError = null;
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), "OUTBOX_RETRY", nameof(OutboxMessage), id.ToString(), null, HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted); return RedirectToAction(nameof(Outbox));
    }
    public async Task<IActionResult> Audit(int page = 1) => View(await audit.GetPagedAsync(null,null,null,null,null,Math.Max(1,page),50,HttpContext.RequestAborted));
    public IActionResult Simulation() { ViewBag.His = simulation.HisMode ?? "None"; ViewBag.Payment = simulation.PaymentMode ?? "None"; return View(); }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Simulation(string his, string payment)
    {
        if (!new[]{"None","Error","Timeout"}.Contains(his) || !new[]{"None","Error","Timeout","DuplicateCallback","RefundError"}.Contains(payment)) return BadRequest();
        simulation.HisMode = his; simulation.PaymentMode = payment;
        await audit.LogAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), "SIMULATION_CHANGED", null, null, $"HIS={his};Payment={payment}", HttpContext.RequestAborted);
        await uow.SaveChangesAsync(HttpContext.RequestAborted); return RedirectToAction(nameof(Simulation));
    }
}