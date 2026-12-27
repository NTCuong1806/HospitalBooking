using System.Security.Claims;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Booking;
using HospitalBooking.Web.ViewModels.Staff;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.Controllers;

[Authorize(Roles = "Receptionist,Admin")]
public class StaffController : Controller
{
    private readonly PatientService _patients;
    private readonly BookingService _booking;
    private readonly CatalogService _catalog;
    private readonly IClock _clock;

    public StaffController(
        PatientService patients,
        BookingService booking,
        CatalogService catalog,
        IClock clock)
    {
        _patients = patients;
        _booking = booking;
        _catalog = catalog;
        _clock = clock;
    }

    // ST01: Tra cứu người bệnh
    [HttpGet]
    public async Task<IActionResult> Patients(string? search, int page = 1)
    {
        var paged = await _patients.SearchPagedAsync(search, page, 10, HttpContext.RequestAborted);
        var vm = new StaffPatientIndexVM
        {
            Search = search,
            Paged = new PagedResult<StaffPatientItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(p => new StaffPatientItemVM
                {
                    Id = p.Id,
                    FullName = p.FullName,
                    DateOfBirth = p.DateOfBirth,
                    Gender = p.Gender,
                    Phone = p.Phone,
                    InsuranceNo = p.InsuranceNo,
                    HisPatientCode = p.HisPatientCode
                }).ToList()
            }
        };
        return View(vm);
    }

    // ST02: Thêm người bệnh hộ
    [HttpGet]
    public IActionResult CreatePatient() => View(new StaffPatientFormVM());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePatient(StaffPatientFormVM model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var res = await _patients.CreateByStaffAsync(
            model.FullName, model.DateOfBirth, model.Gender, model.Phone,
            model.Email, model.NationalId, model.InsuranceNo, actorId, model.HisPatientCode, HttpContext.RequestAborted);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Patients), new { search = model.Phone });
    }

    // ST02: Sửa hồ sơ người bệnh
    [HttpGet]
    public async Task<IActionResult> EditPatient(int id)
    {
        var p = await _patients.GetByIdAsync(id, HttpContext.RequestAborted);
        if (p is null) return NotFound();

        return View(new StaffPatientFormVM
        {
            Id = p.Id,
            FullName = p.FullName,
            DateOfBirth = p.DateOfBirth,
            Gender = p.Gender,
            Phone = p.Phone,
            Email = p.Email,
            MaskedNationalId = _patients.GetMaskedNationalId(p),
            InsuranceNo = p.InsuranceNo,
            HisPatientCode = p.HisPatientCode
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPatient(StaffPatientFormVM model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var res = await _patients.UpdateByStaffAsync(
            model.Id, model.FullName, model.DateOfBirth, model.Gender, model.Phone,
            model.Email, model.NationalId, model.InsuranceNo, model.HisPatientCode, actorId, HttpContext.RequestAborted);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Patients));
    }

    // ST03: Danh sách lịch hẹn
    [HttpGet]
    public async Task<IActionResult> Appointments(string? search, int? doctorId, int? specialtyId, AppointmentStatus? status, Channel? channel, DateOnly? fromDate, DateOnly? toDate, int page = 1)
    {
        var paged = await _booking.GetPagedForStaffAsync(search, doctorId, specialtyId, status, channel, fromDate, toDate, page, 10, HttpContext.RequestAborted);
        var specs = await _catalog.GetActiveSpecialtiesAsync(HttpContext.RequestAborted);
        var docs = await _catalog.GetActiveDoctorsAsync(null, HttpContext.RequestAborted);

        var vm = new StaffAppointmentIndexVM
        {
            Search = search,
            DoctorId = doctorId,
            SpecialtyId = specialtyId,
            Status = status,
            Channel = channel,
            FromDate = fromDate,
            ToDate = toDate,
            Specialties = specs.Select(s => new SelectListItem(s.Name, s.Id.ToString(), s.Id == specialtyId)).ToList(),
            Doctors = docs.Select(d => new SelectListItem($"{d.Title} {d.FullName}".Trim(), d.Id.ToString(), d.Id == doctorId)).ToList(),
            Paged = new PagedResult<StaffAppointmentItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(a =>
                {
                    var latestPay = a.Payments.OrderByDescending(p => p.CreatedAt).FirstOrDefault();
                    return new StaffAppointmentItemVM
                    {
                        Code = a.Code,
                        PatientName = a.Patient?.FullName ?? "",
                        PatientPhone = a.Patient?.Phone ?? "",
                        DoctorName = $"{a.TimeSlot?.Doctor?.Title} {a.TimeSlot?.Doctor?.FullName}".Trim(),
                        SpecialtyName = a.TimeSlot?.Doctor?.Specialty?.Name ?? "",
                        StartVn = _clock.ToVnTime(a.TimeSlot!.StartAt),
                        Status = a.Status,
                        Channel = a.Channel,
                        PaymentSummary = latestPay is null ? "Chưa TT" : $"{latestPay.Status}",
                        DoctorAbsenceFlagged = a.DoctorAbsenceFlaggedAt.HasValue && a.Status is AppointmentStatus.CONFIRMED or AppointmentStatus.SLOT_HELD
                    };
                }).ToList()
            }
        };
        return View(vm);
    }

    // ST04: Chi tiết lịch hẹn (hủy hộ)
    [HttpGet]
    public async Task<IActionResult> AppointmentDetails(string code)
    {
        var appt = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appt is null) return NotFound();

        var cancelPreview = _booking.PreviewCancelRefund(appt, CancelSource.STAFF);
        var vm = new AppointmentDetailsVM
        {
            Code = appt.Code,
            Status = appt.Status,
            Channel = appt.Channel,
            DoctorName = $"{appt.TimeSlot?.Doctor?.Title} {appt.TimeSlot?.Doctor?.FullName}".Trim(),
            SpecialtyName = appt.TimeSlot?.Doctor?.Specialty?.Name ?? "",
            RoomCode = appt.TimeSlot?.Room?.Code ?? "",
            StartVn = _clock.ToVnTime(appt.TimeSlot!.StartAt),
            EndVn = _clock.ToVnTime(appt.TimeSlot.EndAt),
            Fee = appt.TimeSlot.Doctor?.Specialty?.ConsultationFee ?? 0,
            PatientName = appt.Patient?.FullName ?? "",
            PatientPhone = appt.Patient?.Phone ?? "",
            HisPatientCode = appt.Patient?.HisPatientCode,
            Reason = appt.Reason,
            CancelReason = appt.CancelReason,
            DoctorAbsenceFlagged = appt.DoctorAbsenceFlaggedAt.HasValue && appt.Status is AppointmentStatus.CONFIRMED or AppointmentStatus.SLOT_HELD,
            CanCancel = cancelPreview.Allowed,
            CancelBlockReason = cancelPreview.Allowed ? null : cancelPreview.Message,
            CancelRefundMessage = cancelPreview.Allowed ? cancelPreview.Message : null,
            Payments = appt.Payments.Select(p => (p.OrderCode, p.Amount, p.Status, _clock.ToVnTime(p.CreatedAt))).ToList(),
            Refunds = appt.Refunds.Select(r => (r.Amount, r.Percent, r.Reason, r.Status, _clock.ToVnTime(r.CreatedAt))).ToList()
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelAppointment(string code, string? cancelReason)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var res = await _booking.CancelAsync(code, CancelSource.STAFF, cancelReason, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(AppointmentDetails), new { code });
    }

    // ST05: Đặt lịch hộ tại quầy (dùng cả SHARED)
    [HttpGet]
    public async Task<IActionResult> Booking(int patientId, int? specialtyId, int? doctorId, DateOnly? date)
    {
        var patient = await _patients.GetByIdAsync(patientId, HttpContext.RequestAborted);
        if (patient is null)
        {
            TempData["Error"] = "Vui lòng chọn người bệnh trước khi đặt lịch hộ.";
            return RedirectToAction(nameof(Patients));
        }

        var specs = await _catalog.GetActiveSpecialtiesAsync(HttpContext.RequestAborted);
        var docs = await _catalog.GetActiveDoctorsAsync(specialtyId, HttpContext.RequestAborted);
        var selectedDate = date ?? _clock.VnToday;

        var slots = new List<(int, DateTime, string, SlotQuota, SlotStatus)>();
        if (doctorId.HasValue)
        {
            var raw = await _catalog.GetDoctorSlotsForDateAsync(doctorId.Value, selectedDate, HttpContext.RequestAborted);
            var nowUtc = _clock.UtcNow;
            slots = raw.Where(s => s.StartAt > nowUtc)
                .Select(s => (s.Id, _clock.ToVnTime(s.StartAt), s.Room?.Code ?? "", s.Quota, s.Status))
                .ToList();
        }

        return View(new StaffBookingVM
        {
            PatientId = patient.Id,
            PatientName = patient.FullName,
            PatientPhone = patient.Phone,
            SpecialtyId = specialtyId,
            DoctorId = doctorId,
            Date = selectedDate,
            Specialties = specs.Select(s => new SelectListItem(s.Name, s.Id.ToString(), s.Id == specialtyId)).ToList(),
            Doctors = docs.Select(d => new SelectListItem($"{d.Title} {d.FullName}".Trim(), d.Id.ToString(), d.Id == doctorId)).ToList(),
            Slots = slots
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HoldAndConfirmCounter(int patientId, int slotId)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var holdRes = await _booking.StartHoldAsync(slotId, actorId, patientId, Channel.COUNTER, HttpContext.RequestAborted);
        if (!holdRes.Succeeded)
        {
            TempData["Error"] = holdRes.ErrorMessage;
            return RedirectToAction(nameof(Booking), new { patientId });
        }

        var confirmRes = await _booking.ConfirmCashAtCounterAsync(holdRes.Data!.Code, actorId, HttpContext.RequestAborted);
        TempData[confirmRes.Succeeded ? "Success" : "Error"] = confirmRes.Succeeded ? confirmRes.SuccessMessage : confirmRes.ErrorMessage;
        return RedirectToAction(nameof(AppointmentDetails), new { code = holdRes.Data.Code });
    }

    [HttpGet]
    public async Task<IActionResult> Reschedule(string code, DateOnly? date, int? doctorId)
    {
        var ct = HttpContext.RequestAborted;
        var appt = await _booking.GetByCodeAsync(code, ct);
        if (appt is null) return NotFound();
        var check = _booking.ValidateRescheduleEligibility(appt);
        var specialtyId = appt.TimeSlot!.Doctor!.SpecialtyId;
        var doctors = await _catalog.GetActiveDoctorsAsync(specialtyId, ct);
        var selected = date ?? _clock.VnToday;
        var slots = new List<RescheduleSlotOptionVM>();
        foreach (var doctor in doctors.Where(d => !doctorId.HasValue || d.Id == doctorId.Value))
        {
            var items = await _catalog.GetDoctorSlotsForDateAsync(doctor.Id, selected, ct);
            slots.AddRange(items.Where(x => x.Status == SlotStatus.AVAILABLE && x.StartAt > _clock.UtcNow)
                .Select(x => new RescheduleSlotOptionVM { SlotId = x.Id, StartVn = _clock.ToVnTime(x.StartAt), DoctorName = doctor.FullName, RoomCode = x.Room?.Code ?? "" }));
        }
        return View(new RescheduleAppointmentVM { Code = code, CurrentDoctorName = appt.TimeSlot.Doctor.FullName,
            SpecialtyName = appt.TimeSlot.Doctor.Specialty?.Name ?? "", CurrentStartVn = _clock.ToVnTime(appt.TimeSlot.StartAt),
            RescheduleCount = appt.RescheduleCount, MaxReschedules = 2, Eligible = check.Succeeded, IneligibleReason = check.ErrorMessage,
            SelectedDate = selected, FilterDoctorId = doctorId,
            Doctors = doctors.Select(d => new SelectListItem(d.FullName, d.Id.ToString(), d.Id == doctorId)).ToList(), AvailableSlots = slots });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reschedule(string code, int newSlotId)
    {
        var result = await _booking.RescheduleAsync(code, newSlotId, User.FindFirstValue(ClaimTypes.NameIdentifier)!, true, HttpContext.RequestAborted);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? result.SuccessMessage : result.ErrorMessage;
        return RedirectToAction(nameof(AppointmentDetails), new { code });
    }
}
