using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>U02–U06: quy tắc giữ chỗ khung giờ, hủy theo thời hạn và đổi lịch khi giữ chỗ mới thất bại.</summary>
public class SlotHoldRulesTests : DbTestBase
{
    public SlotHoldRulesTests(DbFixture fixture) : base(fixture) { }

    [Fact]
    public async Task U02_Giu_cho_khung_AVAILABLE_thanh_cong_va_HeldUntil_bang_now_cong_HoldMinutes()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));

        var (ok, heldUntil) = await WithScopeAsync(sp => sp.GetRequiredService<SlotService>().TryHoldAsync(f.SlotId, "u-a"));

        Assert.True(ok);
        Assert.Equal(Clock.UtcNow.AddMinutes(10), heldUntil); // HoldMinutes mặc định = 10
        await WithDbAsync(async db =>
        {
            var slot = await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId);
            Assert.Equal(SlotStatus.HELD, slot.Status);
            Assert.Equal("u-a", slot.HeldByUserId);
            Assert.Equal(heldUntil, slot.HeldUntil);
        });
    }

    [Theory]
    [InlineData(SlotStatus.BOOKED)]
    [InlineData(SlotStatus.BLOCKED)]
    public async Task U03_Giu_cho_khung_BOOKED_hoac_BLOCKED_that_bai(SlotStatus status)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithDbAsync(async db =>
        {
            var slot = await db.TimeSlots.FirstAsync(s => s.Id == f.SlotId);
            slot.Status = status;
            await db.SaveChangesAsync();
        });

        var (ok, _) = await WithScopeAsync(sp => sp.GetRequiredService<SlotService>().TryHoldAsync(f.SlotId, "u-a"));

        Assert.False(ok);
        await WithDbAsync(async db =>
            Assert.Equal(status, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status));
    }

    [Fact]
    public async Task U04_Khung_HELD_da_qua_han_giu_cho_thi_duoc_giu_lai()
    {
        // Đặc tả: khung HELD đã quá hạn (tua đồng hồ) thì giữ chỗ được lại.
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithScopeAsync(sp => sp.GetRequiredService<SlotService>().TryHoldAsync(f.SlotId, "u-a"));

        Clock.Advance(TimeSpan.FromMinutes(11));
        var (ok, _) = await WithScopeAsync(sp => sp.GetRequiredService<SlotService>().TryHoldAsync(f.SlotId, "u-b"));

        Assert.True(ok);
    }

    [Theory]
    [InlineData(1, false)]   // còn 1 giờ < 2 giờ: không cho hủy
    [InlineData(3, true)]    // còn 3 giờ >= 2 giờ: cho hủy
    public async Task U05_Huy_lich_trong_hoac_ngoai_thoi_han_CancelBeforeHours(int hoursBeforeSlot, bool expectAllowed)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(hoursBeforeSlot)));
        var (_, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));

        var r = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>()
            .CancelAsync(code, CancelSource.PATIENT, "Bận", "pa"));

        Assert.Equal(expectAllowed, r.Succeeded);
    }

    [Fact]
    public async Task U06_Doi_lich_ma_giu_cho_moi_that_bai_thi_lich_cu_nguyen_ven()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(72)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var newSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(96)));
        await WithDbAsync(async db =>
        {
            (await db.TimeSlots.FirstAsync(s => s.Id == newSlot)).Status = SlotStatus.BOOKED;
            await db.SaveChangesAsync();
        });

        var r = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>().RescheduleAsync(code, newSlot, "pa"));

        Assert.False(r.Succeeded);
        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.Equal(f.SlotId, appt.TimeSlotId);
            Assert.Equal(0, appt.RescheduleCount);
            Assert.Equal(SlotStatus.BOOKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
        });
    }
}
