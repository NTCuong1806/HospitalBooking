using HospitalBooking.Web.Models.Services;

namespace HospitalBooking.Web.BackgroundJobs;

public class HoldExpiryJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<HoldExpiryJob> _logger;

    public HoldExpiryJob(IServiceScopeFactory scopeFactory, ILogger<HoldExpiryJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var slotService = scope.ServiceProvider.GetRequiredService<SlotService>();
                var released = await slotService.ReleaseExpiredHoldsAsync(stoppingToken);
                if (released > 0)
                    _logger.LogInformation("HoldExpiryJob released {Count} expired slot holds.", released);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "HoldExpiryJob error.");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
