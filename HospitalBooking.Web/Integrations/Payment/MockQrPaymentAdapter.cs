using System.Security.Cryptography;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.Payment;

/// <summary>
/// Cổng giả lập thứ hai (ví/QR): khác cổng Mock ở mã giao dịch và thuật toán ký HMAC-SHA512.
/// Chọn bằng cấu hình Payment:Provider = "MockQr"; không phải sửa BookingService hay PaymentService.
/// </summary>
public class MockQrPaymentAdapter : MockPaymentAdapter
{
    public MockQrPaymentAdapter(IOptionsMonitor<PaymentOptions> options, SimulationSettings simulation) : base(options, simulation) { }

    public override string DisplayName => "Ví / QR giả lập";
    public override string TxnPrefix => "QR";

    protected override byte[] ComputeHash(byte[] secret, byte[] body) => HMACSHA512.HashData(secret, body);
}
