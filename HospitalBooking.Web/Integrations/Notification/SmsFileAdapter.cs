using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.Notification;

/// <summary>Kênh gửi thứ hai: ghi mỗi tin một dòng ra tệp Sms:FilePath. Chọn bằng cấu hình Sms:Provider = "File".</summary>
public class SmsFileAdapter : INotificationSender
{
    private readonly IOptionsMonitor<SmsOptions> _options;
    private readonly IClock _clock;
    private readonly SimulationSettings _simulation;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SmsFileAdapter(IOptionsMonitor<SmsOptions> options, IClock clock, SimulationSettings simulation)
    {
        _options = options;
        _clock = clock;
        _simulation = simulation;
    }

    public async Task<bool> SendAsync(OutboxType type, string payload, CancellationToken ct = default)
    {
        await SmsFailureSimulator.ThrowIfFailingAsync(_simulation.SmsMode ?? _options.CurrentValue.SimulatorFailureMode, ct);
        var path = Path.GetFullPath(_options.CurrentValue.FilePath);
        await _writeLock.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.AppendAllTextAsync(path, $"{_clock.ToVnTime(_clock.UtcNow):yyyy-MM-dd HH:mm:ss}\t{type}\t{payload}{Environment.NewLine}", ct);
            return true;
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
