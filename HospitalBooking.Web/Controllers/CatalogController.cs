using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.Controllers;

[AllowAnonymous]
public class CatalogController : Controller
{
    private readonly CatalogService _catalog;
    private readonly IClock _clock;

    public CatalogController(CatalogService catalog, IClock clock)
    {
        _catalog = catalog;
        _clock = clock;
    }

    // S04: Chọn chuyên khoa
    [HttpGet]
    public async Task<IActionResult> Specialties(string? search)
    {
        var list = await _catalog.GetPublicSpecialtiesAsync(search, HttpContext.RequestAborted);
        var vm = new PublicSpecialtiesVM
        {
            Search = search,
            Specialties = list.Select(s => new SpecialtyCardVM
            {
                Id = s.Id,
                Name = s.Name,
                Description = s.Description,
                ConsultationFee = s.ConsultationFee,
                ActiveDoctorCount = s.Doctors.Count
            }).ToList()
        };
        return View(vm);
    }

    // S05: Danh sách bác sĩ
    [HttpGet]
    public async Task<IActionResult> Doctors(int? specialtyId, string? search)
    {
        var specs = await _catalog.GetActiveSpecialtiesAsync(HttpContext.RequestAborted);
        var docs = await _catalog.GetPublicDoctorsAsync(specialtyId, search, HttpContext.RequestAborted);

        var vm = new PublicDoctorsVM
        {
            SpecialtyId = specialtyId,
            Search = search,
            Specialties = specs.Select(s => new SelectListItem(s.Name, s.Id.ToString(), s.Id == specialtyId)).ToList(),
            Doctors = docs.Select(x => new DoctorCardVM
            {
                Id = x.Doctor.Id,
                DisplayName = $"{x.Doctor.Title} {x.Doctor.FullName}".Trim(),
                SpecialtyId = x.Doctor.SpecialtyId,
                SpecialtyName = x.Doctor.Specialty?.Name ?? string.Empty,
                ConsultationFee = x.Doctor.Specialty?.ConsultationFee ?? 0,
                AvailableSlots7Days = x.AvailableCount
            }).ToList()
        };
        return View(vm);
    }

    // S06: Chọn ngày, khung giờ (đọc trực tiếp từ CSDL, không lưu đệm)
    [HttpGet]
    public async Task<IActionResult> Slots(int doctorId, DateOnly? date)
    {
        var doctor = await _catalog.GetDoctorByIdAsync(doctorId, HttpContext.RequestAborted);
        if (doctor is null || !doctor.IsActive)
            return NotFound();

        var todayVn = _clock.VnToday;
        var scheduledDates = await _catalog.GetDoctorScheduledDatesNext14DaysAsync(doctorId, HttpContext.RequestAborted);

        var selectedDate = date ?? scheduledDates.OrderBy(d => d).FirstOrDefault(d => d >= todayVn);
        if (selectedDate == default)
            selectedDate = todayVn;

        var rawSlots = await _catalog.GetDoctorSlotsForDateAsync(doctorId, selectedDate, HttpContext.RequestAborted);
        var nowUtc = _clock.UtcNow;

        var days = Enumerable.Range(0, 14).Select(offset =>
        {
            var d = todayVn.AddDays(offset);
            return new DayTabVM
            {
                Date = d,
                HasSchedule = scheduledDates.Contains(d),
                IsSelected = d == selectedDate
            };
        }).ToList();

        var slots = rawSlots.Select(s => new PublicSlotItemVM
        {
            Id = s.Id,
            StartVn = _clock.ToVnTime(s.StartAt),
            EndVn = _clock.ToVnTime(s.EndAt),
            RoomCode = s.Room?.Code ?? string.Empty,
            Status = s.Status,
            Quota = s.Quota,
            IsPast = s.StartAt <= nowUtc
        }).ToList();

        var vm = new PublicSlotsVM
        {
            DoctorId = doctor.Id,
            DoctorName = $"{doctor.Title} {doctor.FullName}".Trim(),
            SpecialtyId = doctor.SpecialtyId,
            SpecialtyName = doctor.Specialty?.Name ?? string.Empty,
            ConsultationFee = doctor.Specialty?.ConsultationFee ?? 0,
            RoomDisplay = slots.FirstOrDefault()?.RoomCode,
            SelectedDate = selectedDate,
            Days = days,
            Slots = slots
        };

        return View(vm);
    }
}
