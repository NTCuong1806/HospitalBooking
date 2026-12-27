using System.Collections.Concurrent;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>Gateway HIS giả đếm số lần gửi theo MessageId, dùng để chứng minh mỗi thông điệp chỉ gửi một lần (C05).</summary>
public sealed class CountingHis : IHisGateway
{
    public ConcurrentDictionary<Guid, int> Calls { get; } = new();

    public async Task<HisSyncResult> SyncAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
    {
        Calls.AddOrUpdate(messageId, 1, (_, c) => c + 1);
        await Task.Delay(20, ct); // mở rộng cửa sổ đua để lộ lỗi nếu có
        return new HisSyncResult(true);
    }

    public Task<HisSyncResult> CancelAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
        => SyncAppointmentAsync(messageId, payload, ct);
}
