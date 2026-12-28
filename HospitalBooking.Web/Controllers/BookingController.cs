using System.Security.Claims;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Booking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

[Authorize(Roles = "Patient")]
public class BookingController : Controller
{
    private readonly BookingService _booking;
    private readonly PatientService _patients;
    private readonly IClock _clock;

    public BookingController(BookingService booking, PatientService patients, IClock clock)
    {
        _booking = booking;
        _patients = patients;
        _clock = clock;
    }

    // Chưa đăng nhập mà bấm giữ chỗ: đăng nhập xong trình duyệt gọi GET vào đây, đưa người bệnh về lại S06
    [HttpGet]
    public IActionResult Hold(string? returnUrl)
    {
        TempData["Success"] = "Bạn đã đăng nhập. Vui lòng chọn lại khung giờ để giữ chỗ.";
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Specialties", "Catalog");
    }

    // S06 -> POST /Booking/Hold
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Hold(int slotId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var patient = await _patients.GetByUserIdAsync(userId, HttpContext.RequestAborted);
        if (patient is null || !patient.IsProfileComplete)
        {
            TempData["Error"] = PatientService.IncompleteProfileMessage;
            return RedirectToAction("Profile", "Patient");
        }

        var channel = Request.Cookies["HospitalBooking.Kiosk"] == "1" ? Channel.KIOSK : Channel.WEB;
        var res = await _booking.StartHoldAsync(slotId, userId, null, channel, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            TempData["Error"] = res.ErrorMessage;
            return RedirectToAction("Specialties", "Catalog");
        }

        return RedirectToAction(nameof(Confirm), new { code = res.Data!.Code });
    }

    // S07: Xác nhận và giữ chỗ
    [HttpGet]
    public async Task<IActionResult> Confirm(string code)
    {
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        if (appt.Status != AppointmentStatus.SLOT_HELD)
            return RedirectToAction("Details", "Appointment", new { code = appt.Code });

        var vm = new BookingHoldVM
        {
            Code = appt.Code,
            DoctorId = appt.TimeSlot!.DoctorId,
            DoctorName = $"{appt.TimeSlot.Doctor?.Title} {appt.TimeSlot.Doctor?.FullName}".Trim(),
            SpecialtyName = appt.TimeSlot.Doctor?.Specialty?.Name ?? string.Empty,
            RoomCode = appt.TimeSlot.Room?.Code ?? string.Empty,
            StartVn = _clock.ToVnTime(appt.TimeSlot.StartAt),
            ConsultationFee = appt.TimeSlot.Doctor?.Specialty?.ConsultationFee ?? 0,
            PatientName = appt.Patient.FullName,
            PatientPhone = appt.Patient.Phone,
            HoldExpiresAtUtc = appt.HoldExpiresAt ?? _clock.UtcNow,
            ServerNowUtc = _clock.UtcNow,
            Reason = appt.Reason
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProceedToPayment(BookingHoldVM model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(model.Code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var res = await _booking.UpdateHoldDetailsAsync(model.Code, model.Reason, userId, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            TempData["Error"] = res.ErrorMessage;
            return RedirectToAction("Slots", "Catalog", new { doctorId = appt.TimeSlot!.DoctorId });
        }

        return RedirectToAction("Pay", "Payment", new { code = model.Code });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Release(string code)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var doctorId = appt.TimeSlot!.DoctorId;
        var res = await _booking.ReleaseHoldAsync(code, userId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction("Slots", "Catalog", new { doctorId });
    }
}
