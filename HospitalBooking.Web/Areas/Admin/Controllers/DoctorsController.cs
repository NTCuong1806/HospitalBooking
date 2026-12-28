using System.Security.Claims;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class DoctorsController : Controller
{
    private readonly CatalogService _catalog;

    public DoctorsController(CatalogService catalog)
    {
        _catalog = catalog;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, int? specialtyId, bool? isActive, int page = 1)
    {
        var paged = await _catalog.GetDoctorsPagedAsync(search, specialtyId, isActive, page, 10, HttpContext.RequestAborted);
        var specs = await _catalog.GetActiveSpecialtiesAsync(HttpContext.RequestAborted);

        var vm = new DoctorIndexVM
        {
            Search = search,
            SpecialtyId = specialtyId,
            IsActive = isActive,
            Specialties = specs.Select(s => new SelectListItem(s.Name, s.Id.ToString(), s.Id == specialtyId)).ToList(),
            Paged = new PagedResult<DoctorItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(d => new DoctorItemVM
                {
                    Id = d.Id,
                    FullName = d.FullName,
                    Title = d.Title,
                    SpecialtyName = d.Specialty?.Name ?? string.Empty,
                    HisDoctorCode = d.HisDoctorCode,
                    Phone = d.Phone,
                    Email = d.Email,
                    AccountEmail = d.User?.Email,
                    IsActive = d.IsActive
                }).ToList()
            }
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var vm = new DoctorFormVM();
        await PopulateListsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DoctorFormVM model)
    {
        if (!ModelState.IsValid)
        {
            await PopulateListsAsync(model);
            return View(model);
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.CreateDoctorAsync(model.SpecialtyId, model.FullName, model.Title, model.Phone, model.Email, model.HisDoctorCode, model.IsActive, model.UserId, actorId, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            await PopulateListsAsync(model);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var entity = await _catalog.GetDoctorByIdAsync(id, HttpContext.RequestAborted);
        if (entity is null) return NotFound();

        var vm = new DoctorFormVM
        {
            Id = entity.Id,
            SpecialtyId = entity.SpecialtyId,
            FullName = entity.FullName,
            Title = entity.Title,
            Phone = entity.Phone,
            Email = entity.Email,
            HisDoctorCode = entity.HisDoctorCode,
            UserId = entity.UserId,
            IsActive = entity.IsActive
        };
        await PopulateListsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(DoctorFormVM model)
    {
        if (!ModelState.IsValid)
        {
            await PopulateListsAsync(model);
            return View(model);
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.UpdateDoctorAsync(model.Id, model.SpecialtyId, model.FullName, model.Title, model.Phone, model.Email, model.HisDoctorCode, model.IsActive, model.UserId, actorId, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            await PopulateListsAsync(model);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.SoftDeleteDoctorAsync(id, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateListsAsync(DoctorFormVM vm)
    {
        var specs = await _catalog.GetActiveSpecialtiesAsync(HttpContext.RequestAborted);
        vm.Specialties = specs.Select(s => new SelectListItem(s.Name, s.Id.ToString(), s.Id == vm.SpecialtyId)).ToList();
        var accounts = await _catalog.GetLinkableDoctorAccountsAsync(vm.Id > 0 ? vm.Id : null, HttpContext.RequestAborted);
        vm.Accounts = accounts.Select(u => new SelectListItem($"{u.Email} ({u.FullName})", u.Id, u.Id == vm.UserId)).ToList();
    }
}
