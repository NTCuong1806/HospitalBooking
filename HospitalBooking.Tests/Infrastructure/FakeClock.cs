using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>Đồng hồ có thể tua thời gian, dùng cho mọi kiểm thử phụ thuộc thời gian.</summary>
public sealed class FakeClock : IClock
{
    private DateTime _utc;

    public FakeClock(DateTime utcNow) => _utc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

    public DateTime UtcNow => _utc;

    public void Advance(TimeSpan span) => _utc = _utc.Add(span);
}
