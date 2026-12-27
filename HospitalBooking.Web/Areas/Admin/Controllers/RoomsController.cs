using System.Security.Claims;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class RoomsController : Controller
{
    private readonly CatalogService _catalog;

    public RoomsController(CatalogService catalog)
    {
        _catalog = catalog;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, bool? isActive, int page = 1)
    {
        var paged = await _catalog.GetRoomsPagedAsync(search, isActive, page, 10, HttpContext.RequestAborted);
        var vm = new RoomIndexVM
        {
            Search = search,
            IsActive = isActive,
            Paged = new PagedResult<RoomItemVM>
            {
                Page = paged.Page,
                PageSize = paged.PageSize,
                TotalCount = paged.TotalCount,
                Items = paged.Items.Select(r => new RoomItemVM
                {
                    Id = r.Id,
                    Code = r.Code,
                    Name = r.Name,
                    Location = r.Location,
                    IsActive = r.IsActive
                }).ToList()
            }
        };
        return View(vm);
    }

    [HttpGet]
    public IActionResult Create() => View(new RoomFormVM());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RoomFormVM model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.CreateRoomAsync(model.Code, model.Name, model.Location, model.IsActive, actorId, HttpContext.RequestAborted);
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
        var entity = await _catalog.GetRoomByIdAsync(id, HttpContext.RequestAborted);
        if (entity is null) return NotFound();

        return View(new RoomFormVM
        {
            Id = entity.Id,
            Code = entity.Code,
            Name = entity.Name,
            Location = entity.Location,
            IsActive = entity.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RoomFormVM model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var res = await _catalog.UpdateRoomAsync(model.Id, model.Code, model.Name, model.Location, model.IsActive, actorId, HttpContext.RequestAborted);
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
        var res = await _catalog.SoftDeleteRoomAsync(id, actorId, HttpContext.RequestAborted);
        TempData[res.Succeeded ? "Success" : "Error"] = res.Succeeded ? res.SuccessMessage : res.ErrorMessage;
        return RedirectToAction(nameof(Index));
    }
}
