using System.Security.Claims;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class SpecialtiesController : Controller
{
    private readonly CatalogService _catalog;

    public SpecialtiesController(CatalogService catalog)
    {
        _catalog = catalog;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, bool? isActive, int page = 1)
    {
        var paged = await _catalog.GetSpecialtiesPagedAsync(search, isActive, page, 10, HttpContext.RequestAborted);
        var vm = new SpecialtyIndexVM
        {
            Search = search,
            IsActive = isActive,
            Paged = new PagedResult<SpecialtyItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(s => new SpecialtyItemVM
                {
                    Id = s.Id,
                    Name = s.Name,
                    Description = s.Description,
                    ConsultationFee = s.ConsultationFee,
                    IsActive = s.IsActive,
                    DoctorCount = s.Doctors.Count(d => d.IsActive)
                }).ToList()
            }
        };
        return View(vm);
    }

    [HttpGet]
    public IActionResult Create() => View(new SpecialtyFormVM());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SpecialtyFormVM model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.CreateSpecialtyAsync(model.Name, model.Description, model.ConsultationFee, model.IsActive, actorId, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            return View(model);
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var entity = await _catalog.GetSpecialtyByIdAsync(id, HttpContext.RequestAborted);
        if (entity is null) return NotFound();

        return View(new SpecialtyFormVM
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description,
            ConsultationFee = entity.ConsultationFee,
            IsActive = entity.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(SpecialtyFormVM model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.UpdateSpecialtyAsync(model.Id, model.Name, model.Description, model.ConsultationFee, model.IsActive, actorId, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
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
        var res = await _catalog.SoftDeleteSpecialtyAsync(id, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }
}
