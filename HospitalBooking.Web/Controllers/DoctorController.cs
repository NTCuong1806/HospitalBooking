using System.Security.Claims;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Doctor;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.Controllers;

[Authorize(Roles = "Doctor")]
public class DoctorController : Controller
{
    private readonly CatalogService _catalog;
    private readonly SlotService _slots;
    private readonly HisSyncService _hisSync;
    private readonly IClock _clock;

    public DoctorController(CatalogService catalog, SlotService slots, HisSyncService hisSync, IClock clock)
    {
        _catalog = catalog;
        _slots = slots;
        _hisSync = hisSync;
        _clock = clock;
    }

    // D01: Lịch khám của tôi
    [HttpGet]
    public async Task<IActionResult> Schedule(DateOnly? date, bool week = false)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var doctor = await _catalog.GetDoctorByUserIdAsync(userId, HttpContext.RequestAborted);
        if (doctor is null)
        {
            TempData["Error"] = "Tài khoản chưa được liên kết với hồ sơ bác sĩ.";
            return RedirectToAction("Index", "Home");
        }

        var selectedDate = date ?? _clock.VnToday;
        var endDate = week ? selectedDate.AddDays(6) : selectedDate;
        var rawSlots = await _slots.GetDoctorScheduleWithAppointmentsAsync(doctor.Id, selectedDate, endDate, HttpContext.RequestAborted);

        var vm = new DoctorScheduleVM
        {
            DoctorName = $"{doctor.Title} {doctor.FullName}".Trim(),
            SpecialtyName = doctor.Specialty?.Name ?? "",
            SelectedDate = selectedDate,
            WeekView = week,
            Slots = rawSlots.Select(s =>
            {
                var activeAppt = s.Appointments.FirstOrDefault(a => a.Status == AppointmentStatus.CONFIRMED || a.Status == AppointmentStatus.SLOT_HELD);
                return new DoctorScheduleSlotVM
                {
                    StartVn = _clock.ToVnTime(s.StartAt),
                    EndVn = _clock.ToVnTime(s.EndAt),
                    RoomCode = s.Room?.Code ?? "",
                    SlotStatus = s.Status,
                    Quota = s.Quota,
                    AppointmentCode = activeAppt?.Code,
                    AppointmentStatus = activeAppt?.Status,
                    PatientName = activeAppt?.Patient?.FullName,
                    PatientBirthYear = activeAppt?.Patient?.DateOfBirth.Year,
                    HisPatientCode = activeAppt?.Patient?.HisPatientCode,
                    Reason = activeAppt?.Reason
                };
            }).ToList()
        };
        return View(vm);
    }

    // D02: Báo nghỉ đột xuất
    [HttpGet]
    public async Task<IActionResult> Absence()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var doctor = await _catalog.GetDoctorByUserIdAsync(userId, HttpContext.RequestAborted);
        if (doctor is null) return RedirectToAction(nameof(Schedule));

        var today = _clock.VnToday;
        return await AbsenceFormAsync(new DoctorAbsenceVM { FromDate = today, ToDate = today }, doctor);
    }

    /// <summary>Lần gửi đầu chỉ xem trước số lịch hẹn bị ảnh hưởng; chỉ khi <paramref name="confirm"/> mới khóa lịch.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Absence(DoctorAbsenceVM model, bool confirm = false, bool edit = false)
    {
        var ct = HttpContext.RequestAborted;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var doctor = await _catalog.GetDoctorByUserIdAsync(userId, ct);
        if (doctor is null) return RedirectToAction(nameof(Schedule));

        if (model.ByShift && model.WorkScheduleId is null)
            ModelState.AddModelError(nameof(model.WorkScheduleId), "Vui lòng chọn ca làm việc.");
        if (edit || !ModelState.IsValid)
            return await AbsenceFormAsync(model, doctor);

        if (!confirm)
        {
            var preview = model.ByShift
                ? await _hisSync.PreviewDoctorShiftAbsenceAsync(doctor.Id, model.WorkScheduleId!.Value, ct)
                : await _hisSync.PreviewDoctorAbsenceAsync(doctor.Id, model.FromDate, model.ToDate, ct);
            if (preview.Succeeded)
                model.Preview = new AbsencePreviewVM(preview.Data.BlockedSlots, preview.Data.AffectedAppointments);
            else
                ModelState.AddModelError(string.Empty, preview.ErrorMessage!);
            return await AbsenceFormAsync(model, doctor);
        }

        var res = model.ByShift
            ? await _hisSync.HandleDoctorShiftAbsenceAsync(doctor.Id, model.WorkScheduleId!.Value, model.AutoCancelAndRefund, model.Reason, userId, ct)
            : await _hisSync.HandleDoctorAbsenceAsync(doctor.Id, model.FromDate, model.ToDate, model.AutoCancelAndRefund, model.Reason, userId, ct);

        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        var date = model.ByShift
            ? (await _catalog.GetWorkScheduleByIdAsync(model.WorkScheduleId!.Value, ct: ct))?.WorkDate ?? _clock.VnToday
            : model.FromDate;
        return RedirectToAction(nameof(Schedule), new { date = date.ToString("yyyy-MM-dd") });
    }

    private async Task<IActionResult> AbsenceFormAsync(DoctorAbsenceVM model, Doctor doctor)
    {
        model.DoctorName = $"{doctor.Title} {doctor.FullName}".Trim();
        model.Shifts = (await _catalog.GetUpcomingShiftsAsync(doctor.Id, HttpContext.RequestAborted))
            .Select(w => new SelectListItem(
                $"{w.WorkDate:dd/MM/yyyy}, {w.StartTime:HH:mm}–{w.EndTime:HH:mm}, phòng {w.Room?.Code}", w.Id.ToString(), w.Id == model.WorkScheduleId))
            .ToList();
        return View(nameof(Absence), model);
    }
}
