using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Integrations;
using HospitalBooking.Web.Integrations.His;
using HospitalBooking.Web.Integrations.Notification;
using HospitalBooking.Web.Integrations.Payment;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>U17–U19: đổi nhà cung cấp thanh toán, SMS, HIS chỉ bằng cấu hình.</summary>
public class ProviderSelectionTests
{
    private static ServiceProvider Build(params (string Key, string Value)[] settings)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<SimulationSettings>();
        services.AddSingleton<IClock>(new FakeClock(new DateTime(2026, 12, 18, 2, 0, 0, DateTimeKind.Utc)));
        services.AddIntegrations(config);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("Payment:Provider", "Mock", typeof(IPaymentGateway), typeof(MockPaymentAdapter))]
    [InlineData("Payment:Provider", "MockQr", typeof(IPaymentGateway), typeof(MockQrPaymentAdapter))]
    [InlineData("Sms:Provider", "Log", typeof(INotificationSender), typeof(SmsLogAdapter))]
    [InlineData("Sms:Provider", "File", typeof(INotificationSender), typeof(SmsFileAdapter))]
    [InlineData("His:Provider", "Simulator", typeof(IHisGateway), typeof(HisSimulatorAdapter))]
    [InlineData("His:Provider", "Http", typeof(IHisGateway), typeof(HisHttpAdapter))]
    public void U17_Cau_hinh_quyet_dinh_adapter(string key, string value, Type service, Type expected)
    {
        using var sp = Build((key, value));
        Assert.Equal(expected, sp.GetRequiredService(service).GetType());
    }

    [Theory]
    [InlineData("Payment:Provider")]
    [InlineData("Sms:Provider")]
    [InlineData("His:Provider")]
    public void U18_Ten_nha_cung_cap_la_thi_bao_loi_ngay_khi_khoi_dong(string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build((key, "KhongCo")));
        Assert.Contains(key, ex.Message);
    }

    [Fact]
    public async Task U19_Hai_cong_thanh_toan_ky_khac_nhau_va_SMS_ghi_ra_tep()
    {
        var path = Path.Combine(Path.GetTempPath(), "sms-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            using var card = Build(("Payment:Provider", "Mock"));
            using var qr = Build(("Payment:Provider", "MockQr"), ("Sms:Provider", "File"), ("Sms:FilePath", path));
            var cardSignature = card.GetRequiredService<IPaymentGateway>().ComputeSignature("{}");
            var qrGateway = qr.GetRequiredService<IPaymentGateway>();

            Assert.True(qrGateway.VerifySignature("{}", qrGateway.ComputeSignature("{}")));
            Assert.False(qrGateway.VerifySignature("{}", cardSignature));

            Assert.True(await qr.GetRequiredService<INotificationSender>().SendAsync(OutboxType.SMS, "{\"Kind\":\"CONFIRMATION\"}"));
            Assert.Contains("CONFIRMATION", await File.ReadAllTextAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
