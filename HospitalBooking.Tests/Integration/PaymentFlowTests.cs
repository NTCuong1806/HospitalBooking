using System.Text.Json;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I01–I06, I17: luồng giữ chỗ, thanh toán, callback và xử lý callback muộn.</summary>
public class PaymentFlowTests : DbTestBase
{
    public PaymentFlowTests(DbFixture fixture) : base(fixture) { }

    private async Task<(SlotFixture F, int ApptId, string Code, string UserId)> HoldAsync(TimeSpan offset)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, offset));
        var userId = "u-" + Guid.NewGuid().ToString("N")[..8];
        var appt = await WithScopeAsync(async sp =>
        {
            var booking = sp.GetRequiredService<BookingService>();
            var r = await booking.StartHoldAsync(f.SlotId, userId, f.PatientId, Channel.WEB);
            Assert.True(r.Succeeded, r.ErrorMessage);
            return r.Data!;
        });
        return (f, appt.Id, appt.Code, userId);
    }

    private async Task<(string Order, string Raw, string Sig, PaymentCallbackPayload P)> PrepareCallbackAsync(string code, string status, decimal? amountOverride = null, string? txn = null)
    {
        var payment = await WithDbAsync(db => db.Payments.Where(p => p.Appointment!.Code == code).OrderByDescending(p => p.Id).FirstAsync());
        var amount = amountOverride ?? payment.Amount;
        var p = new PaymentCallbackPayload(payment.OrderCode, txn ?? "TXN-" + Guid.NewGuid().ToString("N")[..10], amount, status, Clock.UtcNow);
        var raw = JsonSerializer.Serialize(new { p.OrderCode, p.ProviderTxnId, p.Amount, p.Status });
        var sig = await SignAsync(raw);
        return (payment.OrderCode, raw, sig, p);
    }

    private async Task<(int, string)> CallbackAsync(string raw, string? sig, PaymentCallbackPayload p)
        => await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().HandleCallbackAsync(raw, sig, p));

    [Fact]
    public async Task I01_Thanh_toan_thanh_cong_xac_nhan_lich_va_ghi_outbox()
    {
        var (f, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));
        var (_, raw, sig, p) = await PrepareCallbackAsync(code, "SUCCESS");

        var (status, _) = await CallbackAsync(raw, sig, p);

        Assert.Equal(200, status);
        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            var slot = await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.Equal(SlotStatus.BOOKED, slot.Status);
            Assert.True(await db.OutboxMessages.AnyAsync(o => o.AggregateId == apptId && o.Type == OutboxType.HIS_APPOINTMENT));
            Assert.True(await db.OutboxMessages.AnyAsync(o => o.AggregateId == apptId && o.Type == OutboxType.SMS && o.Payload.Contains("CONFIRMATION")));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "PAYMENT_SUCCESS" && a.EntityId == p.OrderCode));
        });
    }

    [Fact]
    public async Task I03_Callback_gui_lai_khong_tao_them_giao_dich_hay_outbox()
    {
        var (f, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));
        var (_, raw, sig, p) = await PrepareCallbackAsync(code, "SUCCESS", txn: "TXN-DUP-" + apptId);

        await CallbackAsync(raw, sig, p);
        var (second, _) = await CallbackAsync(raw, sig, p);

        Assert.Equal(200, second);
        await WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.Payments.CountAsync(x => x.AppointmentId == apptId && x.Status == PaymentStatus.SUCCESS));
            Assert.Equal(1, await db.OutboxMessages.CountAsync(o => o.AggregateId == apptId && o.Type == OutboxType.HIS_APPOINTMENT));
        });
    }

    [Fact]
    public async Task I04_Sai_chu_ky_hoac_sai_so_tien_thi_tu_choi_va_giu_nguyen_trang_thai()
    {
        var (_, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));
        var (_, raw, _, p) = await PrepareCallbackAsync(code, "SUCCESS");

        var (badSig, _) = await CallbackAsync(raw, "00ff", p);
        var (badAmount, _) = await CallbackAsync(raw, await SignAsync(raw), p with { Amount = 1m });

        Assert.Equal(400, badSig);
        Assert.Equal(400, badAmount);
        await WithDbAsync(async db =>
            Assert.Equal(AppointmentStatus.SLOT_HELD, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).Status));
    }

    [Fact]
    public async Task I02_Callback_that_bai_thi_lich_FAILED_va_khung_gio_tro_lai_AVAILABLE()
    {
        var (f, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));
        var (_, raw, sig, p) = await PrepareCallbackAsync(code, "FAILED");

        await CallbackAsync(raw, sig, p);

        await WithDbAsync(async db =>
        {
            Assert.Equal(AppointmentStatus.FAILED, (await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == apptId)).Status);
            Assert.Equal(PaymentStatus.FAILED, (await db.Payments.AsNoTracking().SingleAsync(x => x.AppointmentId == apptId)).Status);
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().SingleAsync(s => s.Id == f.SlotId)).Status);
        });
    }

    [Fact]
    public async Task I06_Callback_muon_khi_khung_da_co_nguoi_dat_thi_tao_hoan_100_phan_tram()
    {
        var (f, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));

        // Hết hạn giữ chỗ, và khung đã bị người khác đặt
        Clock.Advance(TimeSpan.FromMinutes(11));
        await WithDbAsync(async db =>
        {
            var slot = await db.TimeSlots.FirstAsync(s => s.Id == f.SlotId);
            slot.Status = SlotStatus.BOOKED;
            slot.HeldByUserId = null;
            slot.HeldUntil = null;
            await db.SaveChangesAsync();
        });

        var (_, raw, sig, p) = await PrepareCallbackAsync(code, "SUCCESS");
        await CallbackAsync(raw, sig, p);

        await WithDbAsync(async db =>
        {
            var payment = await db.Payments.AsNoTracking().FirstAsync(x => x.AppointmentId == apptId);
            var refund = await db.Refunds.AsNoTracking().FirstOrDefaultAsync(r => r.AppointmentId == apptId);
            Assert.Equal(PaymentStatus.REFUND_REQUIRED, payment.Status);
            Assert.NotNull(refund);
            Assert.Equal(100, refund!.Percent);
            Assert.Equal(RefundReason.LATE_PAYMENT, refund.Reason);
        });
    }

    [Fact]
    public async Task I05_Callback_muon_khi_khung_con_trong_thi_van_xac_nhan_lich()
    {
        // Đặc tả (Demo_Guide 08_Kiem_thu.md, I05): khung còn trống thì lịch được xác nhận dù đã quá hạn giữ chỗ.
        var (f, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));

        Clock.Advance(TimeSpan.FromMinutes(11));
        var (_, raw, sig, p) = await PrepareCallbackAsync(code, "SUCCESS");
        await CallbackAsync(raw, sig, p);

        await WithDbAsync(async db =>
            Assert.Equal(AppointmentStatus.CONFIRMED, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).Status));
    }

    private async Task<string> SignAsync(string raw)
        => await WithScopeAsync(sp => Task.FromResult(sp.GetRequiredService<IPaymentGateway>().ComputeSignature(raw)));

    [Fact]
    public async Task Tao_thanh_toan_sau_khi_het_gio_giu_cho_bi_tu_choi()
    {
        var (_, _, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        Clock.Advance(TimeSpan.FromMinutes(11));

        var r = await WithScopeAsync(sp => sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));

        Assert.False(r.Succeeded);
        Assert.Contains("hết", r.ErrorMessage);
    }

    [Fact]
    public async Task Callback_thanh_cong_khi_giu_cho_da_qua_han_nhung_chua_duoc_giai_phong_van_xac_nhan_neu_khung_con_trong()
    {
        var (_, apptId, code, _) = await HoldAsync(TimeSpan.FromHours(48));
        await WithScopeAsync(async sp => await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));
        var (_, raw, sig, p) = await PrepareCallbackAsync(code, "SUCCESS");
        Clock.Advance(TimeSpan.FromMinutes(11)); // hết hạn, job giải phóng chưa chạy

        var (status, _) = await CallbackAsync(raw, sig, p);

        Assert.Equal(200, status);
        await WithDbAsync(async db =>
            Assert.Equal(AppointmentStatus.CONFIRMED, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).Status));
    }
}
