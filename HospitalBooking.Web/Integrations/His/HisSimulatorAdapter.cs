using System.Collections.Concurrent;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.His;

public class HisSimulatorAdapter : IHisGateway
{
    private readonly IOptionsMonitor<HisOptions> _options;
    private readonly SimulationSettings _simulation;
    private readonly ILogger<HisSimulatorAdapter> _logger;
    private readonly ConcurrentDictionary<Guid, bool> _processedMessageIds = new();

    public HisSimulatorAdapter(IOptionsMonitor<HisOptions> options, ILogger<HisSimulatorAdapter> logger, SimulationSettings simulation)
    {
        _options = options;
        _simulation = simulation;
        _logger = logger;
    }

    public Task<HisSyncResult> SyncAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
        => SimulateSendAsync("HIS_APPOINTMENT", messageId, payload, ct);

    public Task<HisSyncResult> CancelAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
        => SimulateSendAsync("HIS_CANCEL", messageId, payload, ct);

    private async Task<HisSyncResult> SimulateSendAsync(string op, Guid messageId, string payload, CancellationToken ct)
    {
        if (_processedMessageIds.ContainsKey(messageId))
        {
            _logger.LogInformation("HIS Simulator deduplicated {Op} MessageId={MessageId}", op, messageId);
            return new HisSyncResult(true);
        }

        var mode = _simulation.HisMode ?? _options.CurrentValue.SimulatorFailureMode;
        if (string.Equals(mode, "Timeout", StringComparison.OrdinalIgnoreCase))
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HisSyncResult(false, "HIS Simulator timeout (SimulatorFailureMode=Timeout).");
        }

        if (string.Equals(mode, "Error", StringComparison.OrdinalIgnoreCase))
        {
            return new HisSyncResult(false, "HIS Simulator error (SimulatorFailureMode=Error).");
        }

        _processedMessageIds.TryAdd(messageId, true);
        _logger.LogInformation("HIS Simulator synced {Op} MessageId={MessageId} Payload={Payload}", op, messageId, payload);
        return new HisSyncResult(true);
    }
}
