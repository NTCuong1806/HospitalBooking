using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>Kiểm thử SlotService: giữ chỗ, nhả giữ chỗ có kiểm tra người giữ, lịch bác sĩ và giải phóng giữ chỗ hết hạn.</summary>
public class SlotServiceTests : DbTestBase
{
    public SlotServiceTests(DbFixture fixture) : base(fixture) { }

    private async Task<T> WithSlotsAsync<T>(Func<SlotService, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<SlotService>());
    }

    [Fact]
    public async Task Giu_cho_tra_ve_thoi_han_theo_cau_hinh_va_khung_da_giu_khong_giu_them()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var holdMinutes = Host.Get<IOptions<BookingOptions>>().Value.HoldMinutes;

        var first = await WithSlotsAsync(s => s.TryHoldAsync(f.SlotId, "nguoi-a"));
        var second = await WithSlotsAsync(s => s.TryHoldAsync(f.SlotId, "nguoi-b"));

        Assert.True(first.Success);
        Assert.Equal(Clock.UtcNow.AddMinutes(holdMinutes), first.HeldUntilUtc);
        Assert.False(second.Success);
    }

    [Fact]
    public async Task Nha_giu_cho_chi_thanh_cong_khi_dung_nguoi_giu_va_ghi_nhat_ky()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithSlotsAsync(s => s.TryHoldAsync(f.SlotId, "nguoi-a"));

        var wrongUser = await WithSlotsAsync(s => s.ReleaseHoldAsync(f.SlotId, "nguoi-khac", "nguoi-khac"));
        var stillHeld = await WithDbAsync(db => db.TimeSlots.AsNoTracking().FirstAsync(x => x.Id == f.SlotId));
        var rightUser = await WithSlotsAsync(s => s.ReleaseHoldAsync(f.SlotId, "nguoi-a", "staff-1"));

        Assert.False(wrongUser);
        Assert.Equal(SlotStatus.HELD, stillHeld.Status);
        Assert.True(rightUser);
        await WithDbAsync(async db =>
        {
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(x => x.Id == f.SlotId)).Status);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "SLOT_RELEASED" && a.UserId == "staff-1" && a.EntityId == f.SlotId.ToString()));
        });
    }

    [Fact]
    public async Task Lich_bac_si_theo_khoang_ngay_bao_gom_ca_ngay_cuoi_va_loai_ngoai_khoang()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));

        var inRange = await WithSlotsAsync(s => s.GetDoctorScheduleWithAppointmentsAsync(f.DoctorId, day, day));
        var other = await WithSlotsAsync(s => s.GetDoctorScheduleWithAppointmentsAsync(f.DoctorId, day.AddDays(10), day.AddDays(11)));

        Assert.Contains(inRange, x => x.Id == f.SlotId);
        Assert.Empty(other);
    }

    [Fact]
    public async Task Giai_phong_gio_giu_het_han_va_dat_lich_treo_thanh_EXPIRED()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var userId = "u-exp-" + Guid.NewGuid().ToString("N")[..6];
        var code = await WithScopeAsync(async sp =>
        {
            var r = await sp.GetRequiredService<BookingService>().StartHoldAsync(f.SlotId, userId, f.PatientId, Channel.WEB);
            Assert.True(r.Succeeded, r.ErrorMessage);
            return r.Data!.Code;
        });

        Clock.Advance(TimeSpan.FromMinutes(11));
        var released = await WithSlotsAsync(s => s.ReleaseExpiredHoldsAsync());

        Assert.True(released >= 1);
        await WithDbAsync(async db =>
        {
            Assert.Equal(AppointmentStatus.EXPIRED, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Code == code)).Status);
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
        });
    }

    [Fact]
    public async Task Giai_phong_khung_giu_het_han_khong_co_lich_hen_van_duoc_tinh()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithDbAsync(async db =>
        {
            var slot = await db.TimeSlots.FirstAsync(s => s.Id == f.SlotId);
            slot.Status = SlotStatus.HELD;
            slot.HeldByUserId = "orphan";
            slot.HeldUntil = Clock.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

        var released = await WithSlotsAsync(s => s.ReleaseExpiredHoldsAsync());

        Assert.True(released >= 1);
        await WithDbAsync(async db =>
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status));
    }
}
