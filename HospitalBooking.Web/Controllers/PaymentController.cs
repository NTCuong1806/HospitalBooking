using System.Security.Claims;
using System.Text;
using System.Text.Json;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Payment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalBooking.Web.Controllers;

public class PaymentController : Controller
{
    private readonly PaymentService _paymentService;
    private readonly RefundService _refundService;
    private readonly PatientService _patientService;
    private readonly BookingService _booking;
    private readonly IClock _clock;

    public PaymentController(
        PaymentService paymentService,
        RefundService refundService,
        PatientService patientService,
        BookingService booking,
        IClock clock)
    {
        _paymentService = paymentService;
        _refundService = refundService;
        _patientService = patientService;
        _booking = booking;
        _clock = clock;
    }

    [Authorize(Roles = "Patient,Receptionist,Admin")]
    [HttpGet]
    public async Task<IActionResult> Pay(string code)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var appointment = await _booking.GetByCodeAsync(code, HttpContext.RequestAborted);
        if (appointment is null || (User.IsInRole("Patient") && appointment.Patient?.UserId != userId)) return NotFound();
        var returnBase = Url.Action(nameof(Result), "Payment", null, Request.Scheme)!;
        var res = await _paymentService.CreatePaymentAsync(code, userId, returnBase, HttpContext.RequestAborted);
        if (!res.Succeeded)
        {
            TempData["Error"] = res.ErrorMessage;
            return RedirectToAction("Details", "Appointment", new { code });
        }

        return Redirect(res.Data.RedirectUrl);
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost]
    public async Task<IActionResult> Callback()
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawBody = await reader.ReadToEndAsync(HttpContext.RequestAborted);
        var signature = Request.Headers["X-Signature"].FirstOrDefault();

        PaymentCallbackPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<PaymentCallbackPayload>(rawBody, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return BadRequest("Invalid JSON");
        }

        if (payload is null)
            return BadRequest("Empty payload");

        var (httpStatus, message) = await _paymentService.HandleCallbackAsync(rawBody, signature, payload, HttpContext.RequestAborted);
        return StatusCode(httpStatus, new { message });
    }

    // S08: Kết quả thanh toán
    [Authorize(Roles = "Patient,Receptionist,Admin")]
    [HttpGet]
    public async Task<IActionResult> Result(string order)
    {
        var payment = await _paymentService.GetByOrderCodeAsync(order, HttpContext.RequestAborted);
        if (payment is null)
            return NotFound();

        var appt = payment.Appointment!;
        if (User.IsInRole("Patient") && appt.Patient?.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier)) return NotFound();
        var vm = new PaymentResultVM
        {
            OrderCode = payment.OrderCode,
            AppointmentCode = appt.Code,
            Amount = payment.Amount,
            PaymentStatus = payment.Status,
            AppointmentStatus = appt.Status,
            DoctorName = $"{appt.TimeSlot?.Doctor?.Title} {appt.TimeSlot?.Doctor?.FullName}".Trim(),
            SpecialtyName = appt.TimeSlot?.Doctor?.Specialty?.Name ?? string.Empty,
            StartVn = _clock.ToVnTime(appt.TimeSlot!.StartAt),
            DoctorId = appt.TimeSlot.DoctorId
        };
        return View(vm);
    }

    // S14: Thanh toán và hoàn tiền của người bệnh
    [Authorize(Roles = "Patient")]
    [HttpGet]
    public async Task<IActionResult> History()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var patient = await _patientService.GetByUserIdAsync(userId, HttpContext.RequestAborted);
        if (patient is null)
            return RedirectToAction("Profile", "Patient");

        var payments = await _paymentService.GetByPatientIdAsync(patient.Id, HttpContext.RequestAborted);
        var refunds = await _refundService.GetByPatientIdAsync(patient.Id, HttpContext.RequestAborted);

        var vm = new PaymentHistoryVM
        {
            Payments = payments.Select(p => (p.OrderCode, p.Appointment?.Code ?? "", p.Amount, p.Status, _clock.ToVnTime(p.CreatedAt))).ToList(),
            Refunds = refunds.Select(r => (r.Id, r.Appointment?.Code ?? "", r.Amount, r.Percent, r.Reason, r.Status, _clock.ToVnTime(r.CreatedAt))).ToList()
        };
        return View(vm);
    }
}
