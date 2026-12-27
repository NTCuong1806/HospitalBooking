namespace HospitalBooking.Web.Infrastructure.Options;

public class PaymentOptions
{
    public const string SectionName = "Payment";

    /// <summary>"Mock" (thẻ giả lập) hoặc "MockQr" (ví/QR giả lập).</summary>
    public string Provider { get; set; } = "Mock";
    public string MockSecret { get; set; } = "demo-secret-change-me";
    public string MockFailureMode { get; set; } = "None";
}
