using System.Security.Claims;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Booking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Controllers;

[Authorize(Roles = "Patient")]
public class AppointmentController : Controller
{
    private readonly BookingService _booking;
    private readonly PatientService _patients;
    private readonly CatalogService _catalog;
    private readonly IClock _clock;
    private readonly RefundOptions _refundOptions;

    public AppointmentController(
        BookingService booking,
        PatientService patients,
        CatalogService catalog,
        IClock clock,
        IOptions<RefundOptions> refundOptions)
    {
        _booking = booking;
        _patients = patients;
        _catalog = catalog;
        _clock = clock;
        _refundOptions = refundOptions.Value;
    }

    // S09: Lịch hẹn của tôi
    [HttpGet]
    public async Task<IActionResult> Index(AppointmentStatus? status, DateOnly? fromDate, DateOnly? toDate, int page = 1)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var patient = await _patients.GetByUserIdAsync(userId, HttpContext.RequestAborted);
        if (patient is null)
            return RedirectToAction("Profile", "Patient");

        var paged = await _booking.GetPagedByPatientAsync(patient.Id, status, fromDate, toDate, page, 10, HttpContext.RequestAborted);
        var vm = new AppointmentIndexVM
        {
            Status = status,
            FromDate = fromDate,
            ToDate = toDate,
            Paged = new PagedResult<AppointmentItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(a => new AppointmentItemVM
                {
                    Code = a.Code,
                    DoctorName = $"{a.TimeSlot?.Doctor?.Title} {a.TimeSlot?.Doctor?.FullName}".Trim(),
                    SpecialtyName = a.TimeSlot?.Doctor?.Specialty?.Name ?? string.Empty,
                    RoomCode = a.TimeSlot?.Room?.Code ?? string.Empty,
                    StartVn = _clock.ToVnTime(a.TimeSlot!.StartAt),
                    Status = a.Status,
                    Channel = a.Channel,
                    Fee = a.TimeSlot.Doctor?.Specialty?.ConsultationFee ?? 0
                }).ToList()
            }
        };
        return View(vm);
    }

    // S10: Chi tiết lịch hẹn
    [HttpGet]
    public async Task<IActionResult> Details(string code)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var cancelCheck = _booking.PreviewCancelRefund(appt, CancelSource.PATIENT);
        var rescheduleCheck = _booking.ValidateRescheduleEligibility(appt);

        var vm = new AppointmentDetailsVM
        {
            Code = appt.Code,
            Status = appt.Status,
            Channel = appt.Channel,
            DoctorName = $"{appt.TimeSlot?.Doctor?.Title} {appt.TimeSlot?.Doctor?.FullName}".Trim(),
            SpecialtyName = appt.TimeSlot?.Doctor?.Specialty?.Name ?? string.Empty,
            RoomCode = appt.TimeSlot?.Room?.Code ?? string.Empty,
            StartVn = _clock.ToVnTime(appt.TimeSlot!.StartAt),
            EndVn = _clock.ToVnTime(appt.TimeSlot.EndAt),
            Fee = appt.TimeSlot.Doctor?.Specialty?.ConsultationFee ?? 0,
            PatientName = appt.Patient.FullName,
            PatientPhone = appt.Patient.Phone,
            Reason = appt.Reason,
            CancelReason = appt.CancelReason,
            RescheduleCount = appt.RescheduleCount,
            MaxReschedules = _refundOptions.MaxReschedules,
            HoldExpiresAtUtc = appt.HoldExpiresAt,
            CanPay = appt.Status == AppointmentStatus.SLOT_HELD && appt.HoldExpiresAt > _clock.UtcNow,
            CanCancel = cancelCheck.Allowed,
            CancelBlockReason = cancelCheck.Allowed ? null : cancelCheck.Message,
            CanReschedule = rescheduleCheck.Succeeded,
            RescheduleBlockReason = rescheduleCheck.Succeeded ? null : rescheduleCheck.ErrorMessage,
            Payments = appt.Payments.OrderByDescending(p => p.CreatedAt)
                .Select(p => (p.OrderCode, p.Amount, p.Status, _clock.ToVnTime(p.CreatedAt))).ToList(),
            Refunds = appt.Refunds.OrderByDescending(r => r.CreatedAt)
                .Select(r => (r.Amount, r.Percent, r.Reason, r.Status, _clock.ToVnTime(r.CreatedAt))).ToList()
        };
        return View(vm);
    }

    // S11: Hủy lịch
    [HttpGet]
    public async Task<IActionResult> Cancel(string code)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var preview = _booking.PreviewCancelRefund(appt, CancelSource.PATIENT);
        return View(new CancelAppointmentVM
        {
            Code = appt.Code,
            DoctorName = $"{appt.TimeSlot?.Doctor?.Title} {appt.TimeSlot?.Doctor?.FullName}".Trim(),
            SpecialtyName = appt.TimeSlot?.Doctor?.Specialty?.Name ?? string.Empty,
            StartVn = _clock.ToVnTime(appt.TimeSlot!.StartAt),
            Allowed = preview.Allowed,
            RefundPercent = preview.Percent,
            RefundAmount = preview.Amount,
            PolicyMessage = preview.Message
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(CancelAppointmentVM model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(model.Code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var res = await _booking.CancelAsync(model.Code, CancelSource.PATIENT, model.CancelReason, userId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Details), new { code = model.Code });
    }

    // S12: Đổi lịch
    [HttpGet]
    public async Task<IActionResult> Reschedule(string code, DateOnly? date, int? doctorId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var eligibility = _booking.ValidateRescheduleEligibility(appt);
        var selectedDate = date ?? _clock.VnToday.AddDays(1);
        var specialtyId = appt.TimeSlot!.Doctor!.SpecialtyId;
        var doctors = await _catalog.GetActiveDoctorsAsync(specialtyId, HttpContext.RequestAborted);

        var options = new List<RescheduleSlotOptionVM>();
        if (eligibility.Succeeded)
        {
            var targetDoctors = doctorId.HasValue ? doctors.Where(d => d.Id == doctorId.Value) : doctors;
            var nowUtc = _clock.UtcNow;
            foreach (var doc in targetDoctors)
            {
                var slots = await _catalog.GetDoctorSlotsForDateAsync(doc.Id, selectedDate, HttpContext.RequestAborted);
                foreach (var s in slots.Where(s => s.Status == SlotStatus.AVAILABLE && s.Quota == SlotQuota.ONLINE && s.StartAt > nowUtc && s.Id != appt.TimeSlotId))
                {
                    options.Add(new RescheduleSlotOptionVM
                    {
                        SlotId = s.Id,
                        DoctorName = $"{doc.Title} {doc.FullName}".Trim(),
                        RoomCode = s.Room?.Code ?? string.Empty,
                        StartVn = _clock.ToVnTime(s.StartAt)
                    });
                }
            }
        }

        var vm = new RescheduleAppointmentVM
        {
            Code = appt.Code,
            CurrentDoctorName = $"{appt.TimeSlot.Doctor.Title} {appt.TimeSlot.Doctor.FullName}".Trim(),
            SpecialtyName = appt.TimeSlot.Doctor.Specialty?.Name ?? string.Empty,
            CurrentStartVn = _clock.ToVnTime(appt.TimeSlot.StartAt),
            RescheduleCount = appt.RescheduleCount,
            MaxReschedules = _refundOptions.MaxReschedules,
            Eligible = eligibility.Succeeded,
            IneligibleReason = eligibility.ErrorMessage,
            SelectedDate = selectedDate,
            FilterDoctorId = doctorId,
            Doctors = doctors.Select(d => new SelectListItem($"{d.Title} {d.FullName}".Trim(), d.Id.ToString(), d.Id == doctorId)).ToList(),
            AvailableSlots = options.OrderBy(o => o.StartVn).ToList()
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reschedule(string code, int newSlotId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appt is null || appt.Patient?.UserId != userId)
            return NotFound();

        var res = await _booking.RescheduleAsync(code, newSlotId, userId, allowSharedQuota: false, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(res.Succeeded ? nameof(Details) : nameof(Reschedule), new { code });
    }
}
