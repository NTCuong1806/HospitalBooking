using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Logging;

namespace HospitalBooking.Web.Integrations.Notification;

public class SmsLogAdapter : INotificationSender
{
    private readonly ILogger<SmsLogAdapter> _logger;

    public SmsLogAdapter(ILogger<SmsLogAdapter> logger) => _logger = logger;

    public Task<bool> SendAsync(OutboxType type, string payload, CancellationToken ct = default)
    {
        _logger.LogInformation("[Notification:{Type}] {Payload}", type, payload);
        return Task.FromResult(true);
    }
}
