using System.Diagnostics;
using HospitalBooking.Web.Models;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

[AllowAnonymous]
public class HomeController : Controller
{
    private readonly CatalogService _catalog;

    public HomeController(CatalogService catalog)
    {
        _catalog = catalog;
    }

    // S01: Trang chủ
    public async Task<IActionResult> Index()
    {
        var specialties = await _catalog.GetPublicSpecialtiesAsync(null, HttpContext.RequestAborted);
        var vm = new HomeIndexVM
        {
            FeaturedSpecialties = specialties.Take(6).Select(s => new SpecialtyCardVM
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

    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
        => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
