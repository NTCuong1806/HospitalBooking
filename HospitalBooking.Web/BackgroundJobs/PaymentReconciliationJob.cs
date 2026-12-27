using HospitalBooking.Web.Models.Services;

namespace HospitalBooking.Web.BackgroundJobs;

public class PaymentReconciliationJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentReconciliationJob> _logger;

    public PaymentReconciliationJob(IServiceScopeFactory scopeFactory, ILogger<PaymentReconciliationJob> logger)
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
                var paymentService = scope.ServiceProvider.GetRequiredService<PaymentService>();
                var count = await paymentService.ReconcilePendingPaymentsAsync(stoppingToken);
                if (count > 0)
                    _logger.LogInformation("PaymentReconciliationJob reconciled {Count} pending payments.", count);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "PaymentReconciliationJob error.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
