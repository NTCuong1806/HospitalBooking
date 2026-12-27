using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Integrations.His;
using HospitalBooking.Web.Integrations.Notification;
using HospitalBooking.Web.Integrations.Payment;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations;

/// <summary>
/// Nơi duy nhất chọn adapter cho hệ thống ngoài theo cấu hình (Payment:Provider, Sms:Provider, His:Provider).
/// Thêm nhà cung cấp mới: viết adapter mới và thêm một dòng ở đây. Đổi cấu hình cần khởi động lại ứng dụng.
/// </summary>
public static class IntegrationServiceCollectionExtensions
{
    public static IServiceCollection AddIntegrations(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.SectionName));
        services.Configure<SmsOptions>(configuration.GetSection(SmsOptions.SectionName));
        services.Configure<HisOptions>(configuration.GetSection(HisOptions.SectionName));

        switch (Provider(configuration, "Payment:Provider", "Mock"))
        {
            case "mock": services.AddSingleton<IPaymentGateway, MockPaymentAdapter>(); break;
            case "mockqr": services.AddSingleton<IPaymentGateway, MockQrPaymentAdapter>(); break;
            default: throw Unknown(configuration, "Payment:Provider", "Mock, MockQr");
        }

        switch (Provider(configuration, "Sms:Provider", "Log"))
        {
            case "log": services.AddSingleton<INotificationSender, SmsLogAdapter>(); break;
            case "file": services.AddSingleton<INotificationSender, SmsFileAdapter>(); break;
            default: throw Unknown(configuration, "Sms:Provider", "Log, File");
        }

        services.AddHttpClient(HisHttpAdapter.ClientName, (sp, client) =>
        {
            var his = sp.GetRequiredService<IOptions<HisOptions>>().Value;
            if (!string.IsNullOrWhiteSpace(his.BaseUrl)) client.BaseAddress = new Uri(his.BaseUrl);
        }).AddStandardResilienceHandler();
        switch (Provider(configuration, "His:Provider", "Simulator"))
        {
            case "simulator": services.AddSingleton<IHisGateway, HisSimulatorAdapter>(); break;
            case "http": services.AddSingleton<IHisGateway, HisHttpAdapter>(); break;
            default: throw Unknown(configuration, "His:Provider", "Simulator, Http");
        }

        return services;
    }

    private static string Provider(IConfiguration configuration, string key, string fallback)
        => (string.IsNullOrWhiteSpace(configuration[key]) ? fallback : configuration[key]!).Trim().ToLowerInvariant();

    private static InvalidOperationException Unknown(IConfiguration configuration, string key, string allowed)
        => new($"Cấu hình {key} = \"{configuration[key]}\" không được hỗ trợ. Giá trị hợp lệ: {allowed}.");
}
