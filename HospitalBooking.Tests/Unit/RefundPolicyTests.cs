using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>U13, U14: bảng hoàn phí theo thời gian còn lại và làm tròn tiền hoàn.</summary>
public class RefundPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 2, 0, 0, DateTimeKind.Utc);
    private static readonly RefundOptions Refund = new() { FullRefundBeforeHours = 24, PartialRefundPercent = 50 };
    private static readonly BookingOptions Booking = new() { CancelBeforeHours = 2 };

    private static Appointment Confirmed() => new() { Status = AppointmentStatus.CONFIRMED };
    private static Payment Paid(decimal amount) => new() { Amount = amount, Status = PaymentStatus.SUCCESS };

    [Theory]
    [InlineData(48, 100)]
    [InlineData(24, 100)]
    [InlineData(23.99, 50)]
    [InlineData(2, 50)]
    public void Hoan_theo_bang_gia_tri(double hoursBeforeSlot, int expectedPercent)
    {
        var slotStart = Now.AddHours(hoursBeforeSlot);
        var r = RefundPolicy.Calculate(Confirmed(), slotStart, Paid(200000m), Now, CancelSource.PATIENT, Refund, Booking);

        Assert.True(r.Allowed);
        Assert.Equal(expectedPercent, r.Percent);
    }

    [Fact]
    public void Duoi_2_gio_khong_cho_huy()
    {
        var r = RefundPolicy.Calculate(Confirmed(), Now.AddHours(1.99), Paid(200000m), Now, CancelSource.PATIENT, Refund, Booking);

        Assert.False(r.Allowed);
        Assert.Equal(0, r.Amount);
    }

    [Fact]
    public void Benh_vien_huy_luon_hoan_100_phan_tram_ke_ca_khi_con_it_gio()
    {
        var r = RefundPolicy.Calculate(Confirmed(), Now.AddHours(1), Paid(200000m), Now, CancelSource.HOSPITAL, Refund, Booking);

        Assert.True(r.Allowed);
        Assert.Equal(100, r.Percent);
        Assert.Equal(200000m, r.Amount);
    }

    [Fact]
    public void Chua_thanh_toan_thi_khong_hoan_tien()
    {
        var r = RefundPolicy.Calculate(Confirmed(), Now.AddHours(48), null, Now, CancelSource.PATIENT, Refund, Booking);

        Assert.True(r.Allowed);
        Assert.Equal(0m, r.Amount);
    }

    [Fact]
    public void Lam_tron_xuong_den_dong_va_khong_vuot_so_da_thu()
    {
        // 150.001 đồng x 50% = 75.000,5 -> làm tròn xuống 75.000
        var r = RefundPolicy.Calculate(Confirmed(), Now.AddHours(5), Paid(150001m), Now, CancelSource.PATIENT, Refund, Booking);

        Assert.Equal(75000m, r.Amount);
        Assert.True(r.Amount <= 150001m);
    }
}
