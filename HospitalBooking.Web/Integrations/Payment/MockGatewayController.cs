using System.Text.Json;
using System.Security.Claims;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using HospitalBooking.Web.ViewModels.Payment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.Payment;

// Controller giả lập cổng thanh toán: chỉ hoạt động khi Payment:Provider là một cổng giả lập (Mock, MockQr).

[Authorize(Roles = "Patient,Receptionist,Admin")]
public class MockGatewayController : Controller
{
    private readonly IOptionsMonitor<PaymentOptions> _options;
    private readonly IPaymentGateway _gateway;
    private readonly PaymentService _paymentService;
    private readonly IClock _clock;
    private readonly SimulationSettings _simulation;

    public MockGatewayController(
        IOptionsMonitor<PaymentOptions> options,
        IPaymentGateway gateway,
        PaymentService paymentService,
        IClock clock, SimulationSettings simulation)
    {
        _options = options;
        _gateway = gateway;
        _paymentService = paymentService;
        _clock = clock;
        _simulation = simulation;
    }

    [HttpGet]
    public IActionResult Pay(string order, decimal amount, string returnUrl)
    {
        if (_gateway is not MockPaymentAdapter mock)
            return NotFound();

        return View(new MockGatewayVM
        {
            GatewayName = mock.DisplayName,
            OrderCode = order,
            Amount = amount,
            ReturnUrl = returnUrl,
            FailureMode = _simulation.PaymentMode ?? _options.CurrentValue.MockFailureMode
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SimulateAction(string orderCode, decimal amount, string returnUrl, string actionType)
    {
        if (_gateway is not MockPaymentAdapter mock) return NotFound();
        if (!Uri.TryCreate(returnUrl, UriKind.Absolute, out var target) || target.Scheme != Request.Scheme || target.Authority != Request.Host.Value || target.AbsolutePath != "/Payment/Result") return BadRequest();
        var payment = await _paymentService.GetByOrderCodeAsync(orderCode, HttpContext.RequestAborted);
        if (payment is null || payment.Amount != amount || (User.IsInRole("Patient") && payment.Appointment?.Patient?.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier))) return NotFound();
        var mode = _simulation.PaymentMode ?? _options.CurrentValue.MockFailureMode;
        var now = _clock.UtcNow;

        string status = (actionType == "FAIL" || string.Equals(mode, "Error", StringComparison.OrdinalIgnoreCase))
            ? "FAILED"
            : "SUCCESS";

        var txnId = $"{mock.TxnPrefix}-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";
        mock.RecordSimulatedOutcome(orderCode, status, txnId, amount, status == "SUCCESS" ? now : null);

        if (actionType == "TIMEOUT" || string.Equals(mode, "Timeout", StringComparison.OrdinalIgnoreCase))
        {
            // Cổng đã ghi nhận kết quả nhưng callback không về tới; PaymentReconciliationJob sẽ hỏi lại cổng sau 2 phút
            return Redirect(returnUrl);
        }

        var payload = new PaymentCallbackPayload(orderCode, txnId, amount, status, status == "SUCCESS" ? now : null);
        var rawBody = JsonSerializer.Serialize(payload);
        var signature = _gateway.ComputeSignature(rawBody);

        await _paymentService.HandleCallbackAsync(rawBody, signature, payload, HttpContext.RequestAborted);

        if (string.Equals(mode, "DuplicateCallback", StringComparison.OrdinalIgnoreCase))
        {
            await _paymentService.HandleCallbackAsync(rawBody, signature, payload, HttpContext.RequestAborted);
        }

        return Redirect(returnUrl);
    }
}
