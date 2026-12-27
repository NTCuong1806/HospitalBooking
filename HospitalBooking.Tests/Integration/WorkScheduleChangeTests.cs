using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I17–I22: sửa ca thì khung giờ đổi theo; hủy ca thì lịch hẹn trong ca được hủy kèm hoàn tiền hoặc đánh dấu.</summary>
public class WorkScheduleChangeTests : DbTestBase
{
    public WorkScheduleChangeTests(DbFixture fixture) : base(fixture) { }

    private Task<T> WithCatalogAsync<T>(Func<CatalogService, Task<T>> action)
        => WithScopeAsync(sp => action(sp.GetRequiredService<CatalogService>()));

    private Task<T> WithHisAsync<T>(Func<HisSyncService, Task<T>> action)
        => WithScopeAsync(sp => action(sp.GetRequiredService<HisSyncService>()));

    /// <summary>Tạo ca 08:00–10:00, khung 20 phút (6 khung), sau 5 ngày.</summary>
    private async Task<(SlotFixture F, DateOnly Day, int ScheduleId, List<TimeSlot> Slots)> NewScheduleAsync()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(5);
        var ws = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(8, 0), new TimeOnly(10, 0), 20, true, "admin"));
        Assert.True(ws.Succeeded, ws.ErrorMessage);
        return (f, day, ws.Data!.Id, await SlotsAsync(ws.Data.Id));
    }

    private Task<List<TimeSlot>> SlotsAsync(int scheduleId)
        => WithDbAsync(db => db.TimeSlots.AsNoTracking().Where(s => s.WorkScheduleId == scheduleId).OrderBy(s => s.StartAt).ToListAsync());

    private string Vn(DateTime utc) => ((IClock)Clock).ToVnTime(utc).ToString("HH:mm");

    private Task PayAsync(int apptId) => WithDbAsync(async db =>
    {
        db.Payments.Add(new Payment
        {
            AppointmentId = apptId, OrderCode = "ORD" + Guid.NewGuid().ToString("N")[..12], Amount = 200000m,
            Status = PaymentStatus.SUCCESS, ProviderTxnId = "TXN" + Guid.NewGuid().ToString("N")[..12],
            CreatedAt = Clock.UtcNow, PaidAt = Clock.UtcNow
        });
        await db.SaveChangesAsync();
    });

    [Fact]
    public async Task I17_Sua_gio_ca_thi_khung_cu_bi_bo_va_khung_moi_khop_voi_ca()
    {
        var (f, day, id, before) = await NewScheduleAsync();

        var r = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, f.RoomId, day, new TimeOnly(9, 0), new TimeOnly(11, 0), 20, "admin"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        var after = await SlotsAsync(id);
        Assert.Equal(new[] { "09:00", "09:20", "09:40", "10:00", "10:20", "10:40" }, after.Select(s => Vn(s.StartAt)));
        Assert.All(after, s => Assert.Equal(SlotStatus.AVAILABLE, s.Status));
        Assert.All(after, s => Assert.Equal(SlotQuota.ONLINE, s.Quota)); // ca dưới 7 khung: đều thuộc hạn ngạch trực tuyến 70%
        Assert.Equal(3, after.Count(s => before.Any(b => b.Id == s.Id))); // khung còn khớp được giữ nguyên
    }

    [Fact]
    public async Task I18_Doi_thoi_luong_va_phong_khung_tung_co_lich_hen_khong_bi_xoa()
    {
        var (f, day, id, before) = await NewScheduleAsync();
        var cancelledSlots = new[] { before[0].Id, before[1].Id }; // 08:00 còn trong lưới mới, 08:20 thì không
        foreach (var slotId in cancelledSlots)
        {
            var (_, code) = await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, slotId, f.PatientId, "patient-user"));
            var cancel = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>().CancelAsync(code, CancelSource.PATIENT, "Bận", "patient-user"));
            Assert.True(cancel.Succeeded, cancel.ErrorMessage);
        }
        var newRoom = await WithDbAsync(async db =>
        {
            var room = new Room { Code = "M" + Guid.NewGuid().ToString("N")[..8], Name = "Phòng mới", IsActive = true };
            db.Rooms.Add(room);
            await db.SaveChangesAsync();
            return room.Id;
        });

        var r = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, newRoom, day, new TimeOnly(8, 0), new TimeOnly(10, 0), 30, "admin"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        var after = await SlotsAsync(id);
        var open = after.Where(s => s.Status == SlotStatus.AVAILABLE).ToList();
        Assert.Equal(new[] { "08:00-08:30", "08:30-09:00", "09:00-09:30", "09:30-10:00" }, open.Select(s => $"{Vn(s.StartAt)}-{Vn(s.EndAt)}"));
        Assert.All(open, s => Assert.Equal(newRoom, s.RoomId));
        Assert.Equal(before[0].Id, open[0].Id);
        var locked = Assert.Single(after, s => s.Status == SlotStatus.BLOCKED);
        Assert.Equal(before[1].Id, locked.Id);

        var unblock = await WithCatalogAsync(c => c.ToggleSlotBlockAsync(locked.Id, false, "admin"));
        Assert.False(unblock.Succeeded); // khung ngoài ca không mở lại được
    }

    [Fact]
    public async Task I19_Ca_dang_co_lich_hen_thi_khong_sua_duoc_va_khung_giu_nguyen()
    {
        var (f, day, id, before) = await NewScheduleAsync();
        await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, before[0].Id, f.PatientId, "patient-user"));

        var r = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, f.RoomId, day, new TimeOnly(9, 0), new TimeOnly(11, 0), 20, "admin"));

        Assert.False(r.Succeeded);
        Assert.Equal(before.Select(s => s.Id), (await SlotsAsync(id)).Select(s => s.Id));
    }

    [Fact]
    public async Task I20_Huy_ca_tu_huy_lich_hen_hoan_100_phan_tram_va_gui_SMS()
    {
        var (f, _, id, slots) = await NewScheduleAsync();
        var (paid, _) = await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, slots[0].Id, f.PatientId, "patient-user"));
        await PayAsync(paid);
        var (other, _) = await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, slots[1].Id, f.OtherPatientId, "patient-user"));
        Assert.Equal(2, await WithHisAsync(h => h.CountAffectedByScheduleAsync(id)));

        var r = await WithHisAsync(h => h.CancelWorkScheduleAsync(id, autoCancelAndRefund: true, "Phòng khám bảo trì", "admin"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        Assert.Equal(2, r.Data);
        await WithDbAsync(async db =>
        {
            var appts = await db.Appointments.AsNoTracking().Where(a => a.Id == paid || a.Id == other).ToListAsync();
            Assert.All(appts, a =>
            {
                Assert.Equal(AppointmentStatus.CANCELLED, a.Status);
                Assert.Equal(CancelSource.HOSPITAL, a.CancelSource);
                Assert.Equal("Phòng khám bảo trì", a.CancelReason);
            });
            var refund = await db.Refunds.AsNoTracking().SingleAsync(x => x.AppointmentId == paid);
            Assert.Equal(100, refund.Percent);
            Assert.Equal(200000m, refund.Amount);
            Assert.Equal(2, await db.OutboxMessages.CountAsync(o => o.Type == OutboxType.SMS && (o.AggregateId == paid || o.AggregateId == other) && o.Payload.Contains("CANCELLATION")));
            Assert.Equal(2, await db.OutboxMessages.CountAsync(o => o.Type == OutboxType.HIS_CANCEL && (o.AggregateId == paid || o.AggregateId == other)));
            Assert.Equal(WorkScheduleStatus.CANCELLED, (await db.WorkSchedules.AsNoTracking().FirstAsync(w => w.Id == id)).Status);
        });
        Assert.All(await SlotsAsync(id), s => Assert.Equal(SlotStatus.BLOCKED, s.Status));
        Assert.False((await WithCatalogAsync(c => c.ToggleSlotBlockAsync(slots[0].Id, false, "admin"))).Succeeded);
        Assert.False((await WithHisAsync(h => h.CancelWorkScheduleAsync(id, true, null, "admin"))).Succeeded); // hủy lần hai
    }

    [Fact]
    public async Task I21_Huy_ca_khong_tu_huy_thi_lich_hen_duoc_danh_dau_cho_nhan_vien()
    {
        var (f, _, id, slots) = await NewScheduleAsync();
        var (apptId, _) = await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, slots[0].Id, f.PatientId, "patient-user"));

        var r = await WithHisAsync(h => h.CancelWorkScheduleAsync(id, autoCancelAndRefund: false, null, "admin"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.NotNull(appt.DoctorAbsenceFlaggedAt);
        });
    }

    [Theory]
    [InlineData(true, 100)]  // đã đánh dấu: hủy do bệnh viện
    [InlineData(false, 50)]  // lịch thường: theo chính sách hoàn tiền dưới 24 giờ
    public async Task I22_Nhan_vien_huy_lich_da_danh_dau_thi_hoan_100_phan_tram(bool flagged, int expectedPercent)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(10)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        if (flagged)
            Assert.True((await WithHisAsync(h => h.CancelWorkScheduleAsync(f.ScheduleId, false, null, "admin"))).Succeeded);

        await WithScopeAsync(async sp =>
        {
            var booking = sp.GetRequiredService<BookingService>();
            var appt = await booking.GetByCodeAsync(code);
            Assert.Equal(expectedPercent, booking.PreviewCancelRefund(appt!, CancelSource.STAFF).Percent); // số xem trước khớp số hoàn
            var r = await booking.CancelAsync(code, CancelSource.STAFF, "Đã gọi người bệnh", "staff");
            Assert.True(r.Succeeded, r.ErrorMessage);
            return r;
        });

        await WithDbAsync(async db =>
            Assert.Equal(expectedPercent, (await db.Refunds.AsNoTracking().SingleAsync(x => x.AppointmentId == apptId)).Percent));
    }
}
