using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Data.Repositories;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Integrations.His;
using HospitalBooking.Web.Integrations.Notification;
using HospitalBooking.Web.Integrations.Payment;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>
/// Dựng container DI giống Program.cs nhưng bỏ các HostedService (chạy thủ công trong test),
/// dùng FakeClock và CSDL test.
/// </summary>
public sealed class TestHost : IAsyncDisposable
{
    public ServiceProvider Root { get; }
    public FakeClock Clock { get; }

    public TestHost(string connectionString, FakeClock clock, Action<BookingOptions>? booking = null, Action<PaymentOptions>? payment = null, IHisGateway? his = null)
    {
        Clock = clock;
        var sc = new ServiceCollection();
        sc.AddLogging();
        sc.AddMemoryCache();
        sc.AddDataProtection();
        sc.AddSingleton<IClock>(clock);
        sc.AddDbContext<BookingDbContext>(o => o.UseSqlServer(connectionString));

        sc.Configure<BookingOptions>(o => booking?.Invoke(o));
        sc.Configure<PaymentOptions>(o => payment?.Invoke(o));
        sc.Configure<HisOptions>(_ => { });
        sc.Configure<OutboxOptions>(_ => { });
        sc.Configure<RefundOptions>(_ => { });

        sc.AddSingleton<SimulationSettings>();
        sc.AddSingleton<IPaymentGateway, MockPaymentAdapter>();
        if (his is null) sc.AddSingleton<IHisGateway, HisSimulatorAdapter>();
        else sc.AddSingleton(his);
        sc.AddSingleton<INotificationSender, SmsLogAdapter>();

        sc.AddScoped<IUnitOfWork, UnitOfWork>();
        sc.AddScoped<IAuditLog, AuditLogRepository>();
        sc.AddScoped<IPatientRepository, PatientRepository>();
        sc.AddScoped<ICatalogRepository, CatalogRepository>();
        sc.AddScoped<ISensitiveDataProtector, SensitiveDataProtector>();
        sc.AddScoped<ISlotRepository, SlotRepository>();
        sc.AddScoped<IAppointmentRepository, AppointmentRepository>();
        sc.AddScoped<IPaymentRepository, PaymentRepository>();
        sc.AddScoped<IRefundRepository, RefundRepository>();
        sc.AddScoped<IOutbox, OutboxRepository>();
        sc.AddScoped<IReportRepository, ReportRepository>();

        sc.AddScoped<SlotService>();
        sc.AddScoped<BookingService>();
        sc.AddScoped<PaymentService>();
        sc.AddScoped<RefundService>();
        sc.AddScoped<NotificationService>();
        sc.AddScoped<HisSyncService>();
        sc.AddScoped<ReportService>();
        sc.AddScoped<PatientService>();
        sc.AddScoped<CatalogService>();

        sc.AddSingleton<OutboxDispatcher>();
        sc.AddSingleton<HoldExpiryJob>();
        sc.AddSingleton<PaymentReconciliationJob>();
        sc.AddSingleton<ReminderJob>();

        Root = sc.BuildServiceProvider();
    }

    public AsyncServiceScope Scope() => Root.CreateAsyncScope();

    public T Get<T>() where T : notnull => Root.GetRequiredService<T>();

    public async ValueTask DisposeAsync() => await Root.DisposeAsync();
}
