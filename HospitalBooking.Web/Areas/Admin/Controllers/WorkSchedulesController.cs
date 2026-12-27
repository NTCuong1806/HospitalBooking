using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class WorkSchedulesController : Controller
{
    private readonly CatalogService _catalog;
    private readonly HisSyncService _hisSync;
    private readonly IClock _clock;

    public WorkSchedulesController(CatalogService catalog, HisSyncService hisSync, IClock clock)
    {
        _catalog = catalog;
        _hisSync = hisSync;
        _clock = clock;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? doctorId, int? roomId, DateOnly? fromDate, DateOnly? toDate, int page = 1)
    {
        var paged = await _catalog.GetWorkSchedulesPagedAsync(doctorId, roomId, fromDate, toDate, page, 10, HttpContext.RequestAborted);
        var doctors = await _catalog.GetActiveDoctorsAsync(null, HttpContext.RequestAborted);
        var rooms = await _catalog.GetActiveRoomsAsync(HttpContext.RequestAborted);

        var vm = new WorkScheduleIndexVM
        {
            DoctorId = doctorId,
            RoomId = roomId,
            FromDate = fromDate,
            ToDate = toDate,
            Doctors = doctors.Select(d => new SelectListItem($"{d.Title} {d.FullName}".Trim(), d.Id.ToString(), d.Id == doctorId)).ToList(),
            Rooms = rooms.Select(r => new SelectListItem($"{r.Code} - {r.Name}", r.Id.ToString(), r.Id == roomId)).ToList(),
            Paged = new PagedResult<WorkScheduleItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(w => new WorkScheduleItemVM
                {
                    Id = w.Id,
                    DoctorName = $"{w.Doctor?.Title} {w.Doctor?.FullName}".Trim(),
                    SpecialtyName = w.Doctor?.Specialty?.Name ?? string.Empty,
                    RoomCode = w.Room?.Code ?? string.Empty,
                    WorkDate = w.WorkDate,
                    StartTime = w.StartTime,
                    EndTime = w.EndTime,
                    SlotMinutes = w.SlotMinutes,
                    Status = w.Status,
                    SlotCount = w.TimeSlots.Count
                }).ToList()
            }
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var vm = new WorkScheduleFormVM { WorkDate = _clock.VnToday.AddDays(1) };
        await PopulateDropdownsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WorkScheduleFormVM model)
    {
        if (!ModelState.IsValid)
        {
            await PopulateDropdownsAsync(model);
            return View(model);
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.CreateWorkScheduleAsync(
            model.DoctorId, model.RoomId, model.WorkDate, model.StartTime, model.EndTime,
            model.SlotMinutes, model.GenerateSlotsNow, actorId, HttpContext.RequestAborted);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            await PopulateDropdownsAsync(model);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var ws = await _catalog.GetWorkScheduleByIdAsync(id, false, HttpContext.RequestAborted);
        if (ws is null) return NotFound();

        var vm = new WorkScheduleFormVM
        {
            Id = ws.Id,
            DoctorId = ws.DoctorId,
            RoomId = ws.RoomId,
            WorkDate = ws.WorkDate,
            StartTime = ws.StartTime,
            EndTime = ws.EndTime,
            SlotMinutes = ws.SlotMinutes
        };
        await PopulateDropdownsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(WorkScheduleFormVM model)
    {
        if (!ModelState.IsValid)
        {
            await PopulateDropdownsAsync(model);
            return View(model);
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.UpdateWorkScheduleAsync(
            model.Id, model.DoctorId, model.RoomId, model.WorkDate, model.StartTime, model.EndTime,
            model.SlotMinutes, actorId, HttpContext.RequestAborted);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            await PopulateDropdownsAsync(model);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Cancel(int id)
    {
        var ws = await _catalog.GetWorkScheduleByIdAsync(id, false, HttpContext.RequestAborted);
        if (ws is null) return NotFound();
        if (ws.Status == WorkScheduleStatus.CANCELLED)
        {
            TempData["Error"] = "Ca làm việc đã ở trạng thái hủy.";
            return RedirectToAction(nameof(Index));
        }

        return View(new CancelWorkScheduleVM
        {
            Id = ws.Id,
            DoctorName = $"{ws.Doctor?.Title} {ws.Doctor?.FullName}".Trim(),
            RoomCode = ws.Room?.Code ?? string.Empty,
            WorkDate = ws.WorkDate,
            StartTime = ws.StartTime,
            EndTime = ws.EndTime,
            AffectedAppointments = await _hisSync.CountAffectedByScheduleAsync(id, HttpContext.RequestAborted)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, bool autoCancelAndRefund, [StringLength(300)] string? reason)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Lý do hủy ca tối đa 300 ký tự.";
            return RedirectToAction(nameof(Cancel), new { id });
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _hisSync.CancelWorkScheduleAsync(id, autoCancelAndRefund, reason, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateSlots(int id)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.GenerateSlotsForScheduleAsync(id, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Slots), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateSlotsRange(DateOnly fromDate, DateOnly toDate)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.GenerateSlotsForRangeAsync(fromDate, toDate, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Slots(int id)
    {
        var ws = await _catalog.GetWorkScheduleByIdAsync(id, includeSlots: true, HttpContext.RequestAborted);
        if (ws is null) return NotFound();

        var vm = new ScheduleSlotsVM
        {
            ScheduleId = ws.Id,
            DoctorName = $"{ws.Doctor?.Title} {ws.Doctor?.FullName}".Trim(),
            RoomCode = ws.Room?.Code ?? string.Empty,
            WorkDate = ws.WorkDate,
            StartTime = ws.StartTime,
            EndTime = ws.EndTime,
            ScheduleStatus = ws.Status,
            Slots = ws.TimeSlots.OrderBy(s => s.StartAt).Select(s => new SlotItemVM
            {
                Id = s.Id,
                StartVn = _clock.ToVnTime(s.StartAt),
                EndVn = _clock.ToVnTime(s.EndAt),
                Status = s.Status,
                Quota = s.Quota
            }).ToList()
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSlotBlock(int slotId, int scheduleId, bool block)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.ToggleSlotBlockAsync(slotId, block, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Slots), new { id = scheduleId });
    }

    private async Task PopulateDropdownsAsync(WorkScheduleFormVM vm)
    {
        var doctors = await _catalog.GetActiveDoctorsAsync(null, HttpContext.RequestAborted);
        var rooms = await _catalog.GetActiveRoomsAsync(HttpContext.RequestAborted);
        vm.Doctors = doctors.Select(d => new SelectListItem($"{d.Title} {d.FullName} ({d.Specialty?.Name})".Trim(), d.Id.ToString(), d.Id == vm.DoctorId)).ToList();
        vm.Rooms = rooms.Select(r => new SelectListItem($"{r.Code} - {r.Name}", r.Id.ToString(), r.Id == vm.RoomId)).ToList();
    }
}
