using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I07, I12, I16, U07, U15: giải phóng giữ chỗ quá hạn, hủy có hoàn tiền, đổi lịch.</summary>
public class CancelRescheduleTests : DbTestBase
{
    public CancelRescheduleTests(DbFixture fixture) : base(fixture) { }

    [Fact]
    public async Task I07_Giai_phong_giu_cho_qua_han_khong_dong_vao_khung_da_dat()
    {
        var held = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var bookedSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, held, TimeSpan.FromHours(49)));
        await WithDbAsync(async db =>
        {
            var slot = await db.TimeSlots.FirstAsync(s => s.Id == held.SlotId);
            slot.Status = SlotStatus.HELD;
            slot.HeldByUserId = "x";
            slot.HeldUntil = Clock.UtcNow.AddMinutes(-1);
            var other = await db.TimeSlots.FirstAsync(s => s.Id == bookedSlot);
            other.Status = SlotStatus.BOOKED;
            await db.SaveChangesAsync();
        });

        Clock.Advance(TimeSpan.FromMinutes(1));
        await WithScopeAsync(async sp => await sp.GetRequiredService<SlotService>().ReleaseExpiredHoldsAsync());

        await WithDbAsync(async db =>
        {
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == held.SlotId)).Status);
            Assert.Equal(SlotStatus.BOOKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == bookedSlot)).Status);
        });
    }

    [Fact]
    public async Task I12_Huy_lich_da_thanh_toan_con_tren_24_gio_tao_hoan_100_phan_tram()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));

        var result = await WithScopeAsync(async sp => await sp.GetRequiredService<BookingService>()
            .CancelAsync(code, CancelSource.PATIENT, "Bận", "patient-user"));

        Assert.True(result.Succeeded, result.ErrorMessage);
        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId);
            Assert.Equal(RefundStatus.PENDING, refund.Status);
            Assert.Equal(100, refund.Percent);
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
            Assert.True(await db.OutboxMessages.AnyAsync(o => o.AggregateId == refund.Id && o.Type == OutboxType.PAYMENT_REFUND));
        });
    }

    [Fact]
    public async Task I16_Benh_vien_huy_lich_da_xac_nhan_hoan_100_phan_tram_bat_ke_thoi_gian()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(3)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));

        var result = await WithScopeAsync(async sp => await sp.GetRequiredService<BookingService>()
            .CancelAsync(code, CancelSource.HOSPITAL, "Bác sĩ nghỉ", "admin-user"));

        Assert.True(result.Succeeded, result.ErrorMessage);
        await WithDbAsync(async db =>
            Assert.Equal(100, (await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId)).Percent));
    }

    [Fact]
    public async Task U15_Doi_lich_con_duoi_2_gio_bi_tu_choi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(1)));
        var (_, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var newSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(72)));

        var result = await WithScopeAsync(async sp => await sp.GetRequiredService<BookingService>()
            .RescheduleAsync(code, newSlot, "patient-user"));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task U07_U16_Doi_lich_thanh_cong_chuyen_khung_va_khong_tao_thanh_toan_moi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(72)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var newSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(96)));

        var result = await WithScopeAsync(async sp => await sp.GetRequiredService<BookingService>()
            .RescheduleAsync(code, newSlot, "patient-user"));

        Assert.True(result.Succeeded, result.ErrorMessage);
        await WithDbAsync(async db =>
        {
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
            Assert.Equal(SlotStatus.BOOKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == newSlot)).Status);
            Assert.Equal(1, await db.Payments.CountAsync(p => p.AppointmentId == apptId));
            Assert.Equal(1, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).RescheduleCount);
        });
    }
}
