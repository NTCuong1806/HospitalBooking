using HospitalBooking.Web.Models.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ApiController]
[Route("api/his")]
public class HisWebhookController : ControllerBase
{
    private readonly HisSyncService _hisSync;
    private readonly IConfiguration _config;

    public HisWebhookController(HisSyncService hisSync, IConfiguration config)
    {
        _hisSync = hisSync;
        _config = config;
    }

    public record DoctorScheduleChangeRequest(int DoctorId, DateOnly FromDate, DateOnly ToDate, bool AutoCancelAndRefund = true, string? Reason = null);

    [HttpPost("doctor-schedule-change")]
    public async Task<IActionResult> DoctorScheduleChange([FromBody] DoctorScheduleChangeRequest req)
    {
        var expectedKey = _config["His:ApiKey"];
        if (string.IsNullOrWhiteSpace(expectedKey)) return Unauthorized(new { message = "HIS API key is not configured" });
        {
            var actualKey = Request.Headers["X-His-Api-Key"].FirstOrDefault();
            if (actualKey != expectedKey)
                return Unauthorized(new { message = "Invalid HIS API key" });
        }

        var res = await _hisSync.HandleDoctorAbsenceAsync(
            req.DoctorId, req.FromDate, req.ToDate, req.AutoCancelAndRefund, req.Reason, "HIS_WEBHOOK", HttpContext.RequestAborted);

        if (!res.Succeeded)
            return BadRequest(new { message = res.ErrorMessage });

        return Ok(new
        {
            message = res.SuccessMessage,
            blockedSlots = res.Data.BlockedSlots,
            affectedAppointments = res.Data.AffectedAppointments
        });
    }
}
