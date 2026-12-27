using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Integrations;
using Serilog;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Data.Repositories;
using HospitalBooking.Web.Data.Seed;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Host.UseSerilog((ctx, config) => config.ReadFrom.Configuration(ctx.Configuration)
            .WriteTo.Console().WriteTo.File("logs/hospitalbooking-.log", rollingInterval: RollingInterval.Day));

        var connectionString = builder.Configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' not found.");

        builder.Services.AddDbContext<BookingDbContext>(options =>
            options.UseSqlServer(connectionString));
        builder.Services.AddDatabaseDeveloperPageExceptionFilter();

        builder.Services.AddIdentity<AppUser, IdentityRole>(options =>
            {
                options.SignIn.RequireConfirmedAccount = false;
                options.Password.RequiredLength = 6;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<BookingDbContext>()
            .AddDefaultTokenProviders();

        builder.Services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/AccessDenied";
        });

        builder.Services.Configure<BookingOptions>(builder.Configuration.GetSection(BookingOptions.SectionName));
        builder.Services.Configure<OutboxOptions>(builder.Configuration.GetSection(OutboxOptions.SectionName));
        builder.Services.Configure<RefundOptions>(builder.Configuration.GetSection(RefundOptions.SectionName));

        builder.Services.AddMemoryCache();
        builder.Services.AddSingleton<SimulationSettings>();
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
        builder.Services.AddScoped<IAuditLog, AuditLogRepository>();
        builder.Services.AddScoped<IPatientRepository, PatientRepository>();
        builder.Services.AddScoped<ICatalogRepository, CatalogRepository>();
        builder.Services.AddScoped<ISensitiveDataProtector, SensitiveDataProtector>();
        builder.Services.AddScoped<ISlotRepository, SlotRepository>();
        builder.Services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
        builder.Services.AddScoped<IRefundRepository, RefundRepository>();
        builder.Services.AddScoped<IOutbox, OutboxRepository>();
        builder.Services.AddScoped<IReportRepository, ReportRepository>();
        builder.Services.AddIntegrations(builder.Configuration);
        builder.Services.AddScoped<SlotService>();
        builder.Services.AddScoped<BookingService>();
        builder.Services.AddScoped<PaymentService>();
        builder.Services.AddScoped<RefundService>();
        builder.Services.AddScoped<NotificationService>();
        builder.Services.AddScoped<HisSyncService>();
        builder.Services.AddScoped<ReportService>();
        builder.Services.AddHostedService<HoldExpiryJob>();
        builder.Services.AddHostedService<OutboxDispatcher>();
        builder.Services.AddHostedService<PaymentReconciliationJob>();
        builder.Services.AddHostedService<ReminderJob>();
        builder.Services.AddScoped<PatientService>();
        builder.Services.AddScoped<CatalogService>();
        builder.Services.AddControllersWithViews();

        var app = builder.Build();

        app.UseMiddleware<ExceptionMiddleware>();
        app.UseStatusCodePages("text/html; charset=utf-8", "<h1>Không tìm thấy trang hoặc không thể xử lý yêu cầu ({0})</h1><a href='/'>Về trang chủ</a>");

        if (app.Environment.IsDevelopment())
        {
            app.UseMigrationsEndPoint();
            await DbSeeder.SeedAsync(app.Services);
        }
        else
        {
            app.UseHsts();
        }

        if (args.Contains("--seed-large"))
        {
            await DbSeeder.SeedLargeAsync(app.Services, Console.WriteLine);
            return;
        }

        app.UseHttpsRedirection();
        app.UseStaticFiles();

        app.UseRouting();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapControllerRoute(
            name: "areas",
            pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}");

        await app.RunAsync();
    }
}
