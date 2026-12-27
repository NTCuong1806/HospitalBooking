using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>Gateway HIS có thể "sập" và "sống lại"; đếm số lần HIS nhận thành công theo MessageId.</summary>
public sealed class FlakyHis : IHisGateway
{
    public bool Down { get; set; }
    public ConcurrentDictionary<Guid, int> Delivered { get; } = new();

    public Task<HisSyncResult> SyncAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
    {
        if (Down) return Task.FromResult(new HisSyncResult(false, "HIS timeout (giả lập sập)"));
        Delivered.AddOrUpdate(messageId, 1, (_, c) => c + 1);
        return Task.FromResult(new HisSyncResult(true));
    }

    public Task<HisSyncResult> CancelAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
        => SyncAppointmentAsync(messageId, payload, ct);
}

/// <summary>I08–I10: HIS lỗi không làm hỏng đặt lịch; HIS sống lại thì gửi bù đúng một lần; bác sĩ nghỉ đột xuất.</summary>
public class HisSyncTests : DbTestBase
{
    private static readonly MethodInfo ProcessBatch =
        typeof(OutboxDispatcher).GetMethod("ProcessBatchAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly FlakyHis _his = new();

    public HisSyncTests(DbFixture fixture) : base(fixture) { }

    protected override IHisGateway? His => _his;

    private async Task RunDispatcherOnceAsync()
        => await (Task)ProcessBatch.Invoke(Host.Get<OutboxDispatcher>(), new object[] { CancellationToken.None })!;

    private async Task IsolateOutboxAsync()
        => await WithDbAsync(db => db.OutboxMessages.Where(m => m.Status == OutboxStatus.PENDING)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, OutboxStatus.SENT)));

    /// <summary>Giữ chỗ, thanh toán thành công qua callback; trả về mã lịch hẹn.</summary>
    private async Task<(SlotFixture F, int ApptId, string Code)> BookAndPayAsync(TimeSpan offset)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, offset));
        var appt = await WithScopeAsync(async sp =>
        {
            var r = await sp.GetRequiredService<BookingService>().StartHoldAsync(f.SlotId, "u-his", f.PatientId, Channel.WEB);
            Assert.True(r.Succeeded, r.ErrorMessage);
            return r.Data!;
        });
        var orderCode = await WithScopeAsync(async sp =>
        {
            var c = await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(appt.Code, "u-his", "http://x/return");
            Assert.True(c.Succeeded, c.ErrorMessage);
            return c.Data!.Payment.OrderCode;
        });
        var payload = new PaymentCallbackPayload(orderCode, "TXN-" + appt.Code, 200000m, "SUCCESS", Clock.UtcNow);
        var raw = JsonSerializer.Serialize(new { payload.OrderCode, payload.ProviderTxnId, payload.Amount, payload.Status });
        var sig = await WithScopeAsync(sp => Task.FromResult(sp.GetRequiredService<IPaymentGateway>().ComputeSignature(raw)));
        var (status, _) = await WithScopeAsync(sp => sp.GetRequiredService<PaymentService>().HandleCallbackAsync(raw, sig, payload));
        Assert.Equal(200, status);
        return (f, appt.Id, appt.Code);
    }

    [Fact]
    public async Task I08_HIS_loi_dat_lich_van_thanh_cong_va_outbox_con_PENDING()
    {
        await IsolateOutboxAsync();
        _his.Down = true;
        var (f, apptId, _) = await BookAndPayAsync(TimeSpan.FromHours(48));

        await RunDispatcherOnceAsync();

        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            var slot = await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId);
            var outbox = await db.OutboxMessages.AsNoTracking().FirstAsync(o => o.Type == OutboxType.HIS_APPOINTMENT && o.AggregateId == apptId);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.Equal(SlotStatus.BOOKED, slot.Status);
            Assert.Equal(OutboxStatus.PENDING, outbox.Status);
            Assert.Equal(1, outbox.Attempts);
            Assert.Contains("timeout", outbox.LastError ?? "");
        });
    }

    [Fact]
    public async Task I09_HIS_song_lai_gui_bu_va_HIS_chi_nhan_dung_mot_lan()
    {
        await IsolateOutboxAsync();
        _his.Down = true;
        var (_, apptId, _) = await BookAndPayAsync(TimeSpan.FromHours(48));
        await RunDispatcherOnceAsync();

        _his.Down = false;
        Clock.Advance(TimeSpan.FromMinutes(10));
        await RunDispatcherOnceAsync();
        Clock.Advance(TimeSpan.FromMinutes(10));
        await RunDispatcherOnceAsync(); // lượt thứ hai không được gửi lại thông điệp đã SENT

        await WithDbAsync(async db =>
        {
            var outbox = await db.OutboxMessages.AsNoTracking().FirstAsync(o => o.Type == OutboxType.HIS_APPOINTMENT && o.AggregateId == apptId);
            Assert.Equal(OutboxStatus.SENT, outbox.Status);
            Assert.Equal(1, _his.Delivered.GetValueOrDefault(outbox.MessageId));
        });
    }

    [Fact]
    public async Task I10_Bac_si_nghi_khong_tu_huy_thi_khung_BLOCKED_va_lich_van_ton_tai_co_ghi_nhat_ky()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));

        var r = await WithScopeAsync(sp => sp.GetRequiredService<HisSyncService>()
            .HandleDoctorAbsenceAsync(f.DoctorId, day, day, autoCancelAndRefund: false, "Bác sĩ nghỉ", "his"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        Assert.Equal(1, r.Data!.AffectedAppointments);
        await WithDbAsync(async db =>
        {
            Assert.Equal(SlotStatus.BLOCKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.NotNull(appt.DoctorAbsenceFlaggedAt); // lịch hẹn được đánh dấu, không bị xóa
            Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "DOCTOR_ABSENCE_MARKED_FOR_STAFF"));
        });
    }

    [Fact]
    public async Task I10c_Lich_hen_cua_bac_si_khac_hoac_ngay_khac_khong_bi_danh_dau()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(5);

        var r = await WithScopeAsync(sp => sp.GetRequiredService<HisSyncService>()
            .HandleDoctorAbsenceAsync(f.DoctorId, day, day, autoCancelAndRefund: false, "Bác sĩ nghỉ", "his"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        Assert.Equal(0, r.Data!.AffectedAppointments);
        await WithDbAsync(async db =>
            Assert.Null((await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).DoctorAbsenceFlaggedAt));
    }

    [Fact]
    public async Task I10b_Bac_si_nghi_tu_huy_va_hoan_100_phan_tram_khung_van_BLOCKED()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));

        var r = await WithScopeAsync(sp => sp.GetRequiredService<HisSyncService>()
            .HandleDoctorAbsenceAsync(f.DoctorId, day, day, autoCancelAndRefund: true, "Bác sĩ nghỉ", "his"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        await WithDbAsync(async db =>
        {
            Assert.Equal(AppointmentStatus.CANCELLED, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).Status);
            Assert.Equal(100, (await db.Refunds.AsNoTracking().FirstAsync(x => x.AppointmentId == apptId)).Percent);
            Assert.Equal(SlotStatus.BLOCKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
        });
    }
}
