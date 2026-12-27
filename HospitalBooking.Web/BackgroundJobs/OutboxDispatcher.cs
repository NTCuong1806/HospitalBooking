using System.Text.Json;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.BackgroundJobs;

public class OutboxDispatcher : BackgroundService
{
    private static readonly int[] BackoffSeconds = [5, 30, 120, 600, 3600];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<OutboxOptions> _options;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<OutboxOptions> options,
        ILogger<OutboxDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "OutboxDispatcher error.");
            }

            var delaySec = Math.Max(2, _options.CurrentValue.PollSeconds);
            await Task.Delay(TimeSpan.FromSeconds(delaySec), stoppingToken);
        }
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var outbox = sp.GetRequiredService<IOutbox>();
        var uow = sp.GetRequiredService<IUnitOfWork>();
        var clock = sp.GetRequiredService<IClock>();
        var his = sp.GetRequiredService<IHisGateway>();
        var notifier = sp.GetRequiredService<INotificationSender>();
        var refundService = sp.GetRequiredService<RefundService>();

        var now = clock.UtcNow;
        var maxAttempts = Math.Max(1, _options.CurrentValue.MaxAttempts);

        await using var tx = await uow.BeginTransactionAsync(ct);
        var batch = await outbox.DequeuePendingBatchAsync(20, now, ct);
        if (batch.Count == 0)
        {
            await tx.CommitAsync(ct);
            return;
        }

        foreach (var msg in batch)
        {
            bool ok = false;
            string? err = null;

            try
            {
                switch (msg.Type)
                {
                    case OutboxType.HIS_APPOINTMENT:
                    {
                        var r = await his.SyncAppointmentAsync(msg.MessageId, msg.Payload, ct);
                        ok = r.Succeeded;
                        err = r.ErrorMessage;
                        break;
                    }
                    case OutboxType.HIS_CANCEL:
                    {
                        var r = await his.CancelAppointmentAsync(msg.MessageId, msg.Payload, ct);
                        ok = r.Succeeded;
                        err = r.ErrorMessage;
                        break;
                    }
                    case OutboxType.SMS:
                    case OutboxType.EMAIL:
                    {
                        ok = await notifier.SendAsync(msg.Type, msg.Payload, ct);
                        if (!ok) err = "Notification sender failed.";
                        break;
                    }
                    case OutboxType.PAYMENT_REFUND:
                    {
                        var refundId = ExtractRefundId(msg.Payload);
                        if (refundId > 0)
                        {
                            var res = await refundService.ExecuteGatewayRefundAsync(refundId, ct);
                            ok = res.Succeeded;
                            err = res.ErrorMessage;
                        }
                        else
                        {
                            ok = false;
                            err = "Invalid RefundId in payload.";
                        }
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                ok = false;
                err = ex.Message;
            }

            if (ok)
            {
                msg.Status = OutboxStatus.SENT;
                msg.SentAt = clock.UtcNow;
                msg.LastError = null;
            }
            else
            {
                msg.Attempts++;
                msg.LastError = err is { Length: > 500 } ? err[..500] : err;

                if (msg.Attempts >= maxAttempts)
                {
                    msg.Status = OutboxStatus.FAILED;
                    if (msg.Type == OutboxType.PAYMENT_REFUND)
                    {
                        var refundId = ExtractRefundId(msg.Payload);
                        if (refundId > 0)
                            await refundService.MarkRefundFailedPermanentlyAsync(refundId, msg.LastError ?? "Max attempts reached", ct);
                    }
                }
                else
                {
                    var delay = BackoffSeconds[Math.Min(msg.Attempts - 1, BackoffSeconds.Length - 1)];
                    msg.NextAttemptAt = clock.UtcNow.AddSeconds(delay);
                }
            }
        }

        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static int ExtractRefundId(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.TryGetProperty("RefundId", out var prop) && prop.TryGetInt32(out var id))
                return id;
        }
        catch { }
        return 0;
    }
}
