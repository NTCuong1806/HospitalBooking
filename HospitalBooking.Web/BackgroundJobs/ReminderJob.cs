using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.BackgroundJobs;

public class ReminderJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<BookingOptions> _bookingOptions;
    private readonly ILogger<ReminderJob> _logger;

    public ReminderJob(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<BookingOptions> bookingOptions,
        ILogger<ReminderJob> logger)
    {
        _scopeFactory = scopeFactory;
        _bookingOptions = bookingOptions;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var sp = scope.ServiceProvider;
                var appointments = sp.GetRequiredService<IAppointmentRepository>();
                var notifications = sp.GetRequiredService<NotificationService>();
                var uow = sp.GetRequiredService<IUnitOfWork>();
                var clock = sp.GetRequiredService<IClock>();

                var now = clock.UtcNow;
                var windowEnd = now.AddHours(_bookingOptions.CurrentValue.ReminderHoursBefore);
                var list = await appointments.GetUpcomingConfirmedForReminderAsync(now, windowEnd, stoppingToken);

                foreach (var appt in list)
                {
                    await notifications.EnqueueReminderAsync(
                        appt,
                        appt.Patient!.Phone,
                        appt.TimeSlot!.StartAt,
                        $"{appt.TimeSlot.Doctor?.Title} {appt.TimeSlot.Doctor?.FullName}".Trim(),
                        stoppingToken);
                }

                if (list.Count > 0)
                {
                    await uow.SaveChangesAsync(stoppingToken);
                    _logger.LogInformation("ReminderJob enqueued {Count} reminders.", list.Count);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "ReminderJob error.");
            }

            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }
}
