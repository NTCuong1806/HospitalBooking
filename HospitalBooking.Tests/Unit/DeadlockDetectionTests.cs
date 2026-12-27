using System.Reflection;
using HospitalBooking.Web.Models.Services;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>Nhận diện lỗi deadlock trong chuỗi ngoại lệ (dùng cho lớp thử lại của BookingService).</summary>
public class DeadlockDetectionTests
{
    private static bool Detect(Exception ex)
    {
        var m = typeof(BookingService).GetMethod("IsDeadlockVictim", BindingFlags.NonPublic | BindingFlags.Static)!;
        return (bool)m.Invoke(null, new object[] { ex })!;
    }

    [Fact]
    public void Ngoai_le_khong_phai_deadlock_khong_bi_nhan_nham_ke_ca_khi_long_nhau()
    {
        var plain = new InvalidOperationException("khác", new TimeoutException("hết giờ"));
        Assert.False(Detect(plain));
        Assert.False(Detect(new Exception("đơn lẻ")));
    }
}
