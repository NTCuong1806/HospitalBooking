using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Integrations.Payment;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I11: đối soát thanh toán PENDING, xử lý như callback (PaymentService.ReconcilePendingPaymentsAsync).</summary>
public class ReconciliationTests : DbTestBase
{
    public ReconciliationTests(DbFixture fixture) : base(fixture) { }

    /// <summary>Giữ chỗ, tạo thanh toán PENDING rồi cho thời gian trôi qua hơn ngưỡng đối soát (2 phút).</summary>
    private async Task<(int ApptId, string Code, string OrderCode, decimal Amount)> PendingPaymentAsync(TimeSpan slotOffset, TimeSpan age)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, slotOffset));
        var userId = "u-" + Guid.NewGuid().ToString("N")[..8];
        var code = await WithScopeAsync(async sp =>
        {
            var r = await sp.GetRequiredService<BookingService>().StartHoldAsync(f.SlotId, userId, f.PatientId, Channel.WEB);
            Assert.True(r.Succeeded, r.ErrorMessage);
            return r.Data!.Code;
        });
        await WithScopeAsync(async sp =>
            await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(code, "u", "http://x/return"));
        Clock.Advance(age);

        var payment = await WithDbAsync(db => db.Payments.AsNoTracking()
            .Where(p => p.Appointment!.Code == code).OrderByDescending(p => p.Id).FirstAsync());
        return (payment.AppointmentId, code, payment.OrderCode, payment.Amount);
    }

    private MockPaymentAdapter Gateway() => (MockPaymentAdapter)Host.Get<IPaymentGateway>();

    private async Task<int> ReconcileAsync()
        => await WithScopeAsync(sp => sp.GetRequiredService<PaymentService>().ReconcilePendingPaymentsAsync());

    [Fact]
    public async Task I11a_PENDING_qua_nguong_cong_bao_SUCCESS_xac_nhan_lich_nhu_callback()
    {
        var (apptId, code, orderCode, amount) = await PendingPaymentAsync(TimeSpan.FromHours(48), TimeSpan.FromMinutes(3));
        Gateway().RecordSimulatedOutcome(orderCode, "SUCCESS", "TXN-RECON-" + apptId, amount, Clock.UtcNow);

        var processed = await ReconcileAsync();

        Assert.True(processed >= 1, "Phải đối soát ít nhất một thanh toán PENDING quá hạn.");
        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            var pay = await db.Payments.AsNoTracking().FirstAsync(p => p.OrderCode == orderCode);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.Equal(PaymentStatus.SUCCESS, pay.Status);
            Assert.Equal("TXN-RECON-" + apptId, pay.ProviderTxnId);
            Assert.True(await db.OutboxMessages.AnyAsync(o => o.Type == OutboxType.HIS_APPOINTMENT && o.AggregateId == apptId));
        });

        // Đối soát lần hai không xử lý lại thanh toán đã xong: trạng thái và mã giao dịch không đổi
        await ReconcileAsync();
        await WithDbAsync(async db =>
        {
            var pay = await db.Payments.AsNoTracking().FirstAsync(p => p.OrderCode == orderCode);
            Assert.Equal(PaymentStatus.SUCCESS, pay.Status);
            Assert.Equal("TXN-RECON-" + apptId, pay.ProviderTxnId);
        });
    }

    [Fact]
    public async Task I11b_PENDING_chua_qua_nguong_khong_bi_doi_soat()
    {
        var (apptId, _, orderCode, amount) = await PendingPaymentAsync(TimeSpan.FromHours(48), TimeSpan.FromMinutes(1));
        Gateway().RecordSimulatedOutcome(orderCode, "SUCCESS", "TXN-EARLY-" + apptId, amount, Clock.UtcNow);

        await ReconcileAsync();

        await WithDbAsync(async db =>
        {
            var pay = await db.Payments.AsNoTracking().FirstAsync(p => p.OrderCode == orderCode);
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            Assert.Equal(PaymentStatus.PENDING, pay.Status);
            Assert.Equal(AppointmentStatus.SLOT_HELD, appt.Status);
        });
    }

    [Fact]
    public async Task I11c_Cong_van_PENDING_thi_giu_nguyen_trang_thai()
    {
        var (apptId, _, orderCode, _) = await PendingPaymentAsync(TimeSpan.FromHours(48), TimeSpan.FromMinutes(3));
        Gateway().RecordSimulatedOutcome(orderCode, "PENDING", null, 0, null);

        await ReconcileAsync();

        await WithDbAsync(async db =>
        {
            var pay = await db.Payments.AsNoTracking().FirstAsync(p => p.OrderCode == orderCode);
            Assert.Equal(PaymentStatus.PENDING, pay.Status);
            Assert.Equal(AppointmentStatus.SLOT_HELD, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).Status);
        });
    }

    [Fact]
    public async Task I11d_Cong_bao_FAILED_thi_khong_xac_nhan_lich()
    {
        var (apptId, _, orderCode, amount) = await PendingPaymentAsync(TimeSpan.FromHours(48), TimeSpan.FromMinutes(3));
        Gateway().RecordSimulatedOutcome(orderCode, "FAILED", null, amount, null);

        var processed = await ReconcileAsync();

        Assert.True(processed >= 1);
        await WithDbAsync(async db =>
        {
            var pay = await db.Payments.AsNoTracking().FirstAsync(p => p.OrderCode == orderCode);
            Assert.NotEqual(PaymentStatus.SUCCESS, pay.Status);
            Assert.NotEqual(AppointmentStatus.CONFIRMED, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId)).Status);
        });
    }
}
