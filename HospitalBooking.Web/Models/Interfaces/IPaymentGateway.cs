namespace HospitalBooking.Web.Models.Interfaces;

public record PaymentGatewayCreateResult(string RedirectUrl);
public record PaymentGatewayQueryResult(string Status, string? ProviderTxnId, decimal Amount, DateTime? PaidAtUtc);
public record PaymentGatewayRefundResult(bool Succeeded, string? ProviderRefundId, string? ErrorMessage);

public interface IPaymentGateway
{
    Task<PaymentGatewayCreateResult> CreatePaymentAsync(string orderCode, decimal amount, string returnUrl, CancellationToken ct = default);
    Task<PaymentGatewayQueryResult> QueryStatusAsync(string orderCode, CancellationToken ct = default);
    Task<PaymentGatewayRefundResult> RefundAsync(int refundId, string providerTxnId, decimal amount, CancellationToken ct = default);
    string ComputeSignature(string rawBody);
    bool VerifySignature(string rawBody, string? signatureHeader);
}
