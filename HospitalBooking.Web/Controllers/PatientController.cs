using System.Security.Claims;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Booking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

[Authorize(Roles = "Patient")]
public class PatientController : Controller
{
    private readonly PatientService _patients;

    public PatientController(PatientService patients)
    {
        _patients = patients;
    }

    // S13: Hồ sơ của tôi
    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var patient = await _patients.GetByUserIdAsync(userId, HttpContext.RequestAborted);
        if (patient is null)
        {
            await _patients.CreateInitialProfileAsync(userId, User.Identity?.Name ?? "Người bệnh", "", User.Identity?.Name ?? "", HttpContext.RequestAborted);
            patient = await _patients.GetByUserIdAsync(userId, HttpContext.RequestAborted);
        }

        var vm = new PatientProfileVM
        {
            FullName = patient!.FullName,
            DateOfBirth = patient.IsProfileComplete ? patient.DateOfBirth : null,
            Gender = patient.IsProfileComplete ? patient.Gender : null,
            Phone = patient.Phone,
            Email = patient.Email,
            MaskedNationalId = _patients.GetMaskedNationalId(patient),
            InsuranceNo = patient.InsuranceNo,
            HisPatientCode = patient.HisPatientCode
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(PatientProfileVM model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var patient = await _patients.GetByUserIdAsync(userId, HttpContext.RequestAborted);
        if (patient is null) return NotFound();

        if (!ModelState.IsValid)
        {
            model.MaskedNationalId = _patients.GetMaskedNationalId(patient);
            model.HisPatientCode = patient.HisPatientCode;
            return View(model);
        }

        var firstCompletion = !patient.IsProfileComplete;
        var res = await _patients.UpdateProfileAsync(
            patient.Id, model.FullName, model.DateOfBirth!.Value, model.Gender!.Value,
            model.Phone, model.Email, model.NationalId, model.InsuranceNo,
            userId, HttpContext.RequestAborted);

        if (!res.Succeeded)
        {
            ModelState.AddModelError(string.Empty, res.ErrorMessage!);
            model.MaskedNationalId = _patients.GetMaskedNationalId(patient);
            model.HisPatientCode = patient.HisPatientCode;
            return View(model);
        }

        if (firstCompletion)
        {
            TempData["Success"] = "Hồ sơ đã hoàn thiện. Bạn có thể chọn chuyên khoa để đặt lịch.";
            return RedirectToAction("Specialties", "Catalog");
        }

        TempData["Success"] = res.SuccessMessage;
        return RedirectToAction(nameof(Profile));
    }
}
