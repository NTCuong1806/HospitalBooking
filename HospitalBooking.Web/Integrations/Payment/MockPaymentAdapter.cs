using System.Collections.Concurrent;
using HospitalBooking.Web.Infrastructure;
using System.Security.Cryptography;
using System.Text;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.Payment;

public class MockPaymentAdapter : IPaymentGateway
{
    private readonly IOptionsMonitor<PaymentOptions> _options;
    private readonly SimulationSettings _simulation;
    private readonly ConcurrentDictionary<int, string> _processedRefunds = new();
    private readonly ConcurrentDictionary<string, PaymentGatewayQueryResult> _orderStates = new();

    public MockPaymentAdapter(IOptionsMonitor<PaymentOptions> options, SimulationSettings simulation)
    {
        _options = options;
        _simulation = simulation;
    }

    /// <summary>Tên cổng hiện trên trang thanh toán giả lập.</summary>
    public virtual string DisplayName => "Thẻ giả lập";

    /// <summary>Tiền tố mã giao dịch do cổng cấp.</summary>
    public virtual string TxnPrefix => "MOCK";

    protected virtual byte[] ComputeHash(byte[] secret, byte[] body) => HMACSHA256.HashData(secret, body);

    public Task<PaymentGatewayCreateResult> CreatePaymentAsync(string orderCode, decimal amount, string returnUrl, CancellationToken ct = default)
    {
        _orderStates[orderCode] = new PaymentGatewayQueryResult("PENDING", null, amount, null);
        var fullReturn = $"{returnUrl}?order={Uri.EscapeDataString(orderCode)}";
        var encodedReturn = Uri.EscapeDataString(fullReturn);
        var url = $"/MockGateway/Pay?order={Uri.EscapeDataString(orderCode)}&amount={amount:0}&returnUrl={encodedReturn}";
        return Task.FromResult(new PaymentGatewayCreateResult(url));
    }

    public void RecordSimulatedOutcome(string orderCode, string status, string? txnId, decimal amount, DateTime? paidAtUtc)
    {
        _orderStates[orderCode] = new PaymentGatewayQueryResult(status, txnId, amount, paidAtUtc);
    }

    public Task<PaymentGatewayQueryResult> QueryStatusAsync(string orderCode, CancellationToken ct = default)
    {
        if (_orderStates.TryGetValue(orderCode, out var state))
            return Task.FromResult(state);

        return Task.FromResult(new PaymentGatewayQueryResult("PENDING", null, 0, null));
    }

    public Task<PaymentGatewayRefundResult> RefundAsync(int refundId, string providerTxnId, decimal amount, CancellationToken ct = default)
    {
        if (_processedRefunds.TryGetValue(refundId, out var existingId))
            return Task.FromResult(new PaymentGatewayRefundResult(true, existingId, null));

        if (string.Equals((_simulation.PaymentMode ?? _options.CurrentValue.MockFailureMode), "RefundError", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new PaymentGatewayRefundResult(false, null, "Cổng thanh toán giả lập từ chối hoàn tiền (MockFailureMode=RefundError)."));

        var refundTxnId = $"RF-{TxnPrefix}-{refundId}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        _processedRefunds.TryAdd(refundId, refundTxnId);
        return Task.FromResult(new PaymentGatewayRefundResult(true, refundTxnId, null));
    }

    public string ComputeSignature(string rawBody)
    {
        var secret = Encoding.UTF8.GetBytes(_options.CurrentValue.MockSecret);
        var bodyBytes = Encoding.UTF8.GetBytes(rawBody);
        return Convert.ToHexString(ComputeHash(secret, bodyBytes)).ToLowerInvariant();
    }

    public bool VerifySignature(string rawBody, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader))
            return false;

        var expected = ComputeSignature(rawBody);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(signatureHeader.Trim().ToLowerInvariant());

        return expectedBytes.Length == actualBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
