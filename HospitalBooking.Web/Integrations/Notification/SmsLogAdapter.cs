using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.Notification;

public class SmsLogAdapter : INotificationSender
{
    private readonly ILogger<SmsLogAdapter> _logger;
    private readonly IOptionsMonitor<SmsOptions> _options;
    private readonly SimulationSettings _simulation;

    public SmsLogAdapter(ILogger<SmsLogAdapter> logger, IOptionsMonitor<SmsOptions> options, SimulationSettings simulation)
    {
        _logger = logger;
        _options = options;
        _simulation = simulation;
    }

    public async Task<bool> SendAsync(OutboxType type, string payload, CancellationToken ct = default)
    {
        await SmsFailureSimulator.ThrowIfFailingAsync(_simulation.SmsMode ?? _options.CurrentValue.SimulatorFailureMode, ct);
        _logger.LogInformation("[Notification:{Type}] {Payload}", type, payload);
        return true;
    }
}
