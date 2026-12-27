using System.Reflection;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I12–I15: hoàn tiền đi qua outbox (PAYMENT_REFUND) và OutboxDispatcher.</summary>
public class RefundOutboxTests : DbTestBase
{
    private static readonly MethodInfo ProcessBatch =
        typeof(OutboxDispatcher).GetMethod("ProcessBatchAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

    public RefundOutboxTests(DbFixture fixture) : base(fixture) { }

    /// <summary>Chạy đúng một lượt xử lý lô của dispatcher.</summary>
    private async Task RunDispatcherOnceAsync()
    {
        var d = Host.Get<OutboxDispatcher>();
        await (Task)ProcessBatch.Invoke(d, new object[] { CancellationToken.None })!;
    }

    /// <summary>Các thông điệp PENDING còn sót từ test khác dùng chung CSDL sẽ làm đầy lô 20; đánh dấu xong để cô lập.</summary>
    private async Task IsolateOutboxAsync()
    {
        await WithDbAsync(db => db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.PENDING)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, OutboxStatus.SENT)));
    }

    private async Task<(int ApptId, string Code, int PaymentId)> CancelPaidAsync(TimeSpan slotOffset, decimal amount = 200000m)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, slotOffset, SlotQuota.ONLINE, amount));
        var booked = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f, amount));
        var r = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>().CancelAsync(booked.Code, CancelSource.PATIENT, "Bận", "pa"));
        Assert.True(r.Succeeded, r.ErrorMessage);
        return booked;
    }

    [Fact]
    public async Task I13_Dispatcher_hoan_tien_thanh_cong_cap_nhat_refund_va_payment()
    {
        await IsolateOutboxAsync();
        var (apptId, _, paymentId) = await CancelPaidAsync(TimeSpan.FromHours(48));

        await RunDispatcherOnceAsync();

        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId);
            var payment = await db.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
            var outbox = await db.OutboxMessages.AsNoTracking().FirstAsync(o => o.Type == OutboxType.PAYMENT_REFUND && o.AggregateId == apptId);
            Assert.Equal(RefundStatus.SUCCESS, refund.Status);
            Assert.False(string.IsNullOrEmpty(refund.ProviderRefundId));
            Assert.Equal(PaymentStatus.REFUNDED, payment.Status);
            Assert.Equal(OutboxStatus.SENT, outbox.Status);
        });
    }

    [Fact]
    public async Task I13b_Huy_trong_2_den_24_gio_hoan_50_phan_tram_va_dat_PARTIALLY_REFUNDED()
    {
        await IsolateOutboxAsync();
        var (apptId, _, paymentId) = await CancelPaidAsync(TimeSpan.FromHours(12), 200000m);

        await RunDispatcherOnceAsync();

        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId);
            var payment = await db.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId);
            Assert.Equal(50, refund.Percent);
            Assert.Equal(100000m, refund.Amount);
            Assert.Equal(RefundStatus.SUCCESS, refund.Status);
            Assert.Equal(PaymentStatus.PARTIALLY_REFUNDED, payment.Status);
        });
    }

    [Fact]
    public async Task I14_Cong_tu_choi_hoan_tien_thu_lai_theo_back_off_va_het_luot_thi_refund_FAILED()
    {
        await IsolateOutboxAsync();
        Host.Get<SimulationSettings>().PaymentMode = "RefundError";
        var (apptId, _, _) = await CancelPaidAsync(TimeSpan.FromHours(48));

        // Lượt 1..4: thất bại, còn thử lại (PENDING). Mỗi lượt tua đồng hồ qua thời gian back-off.
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            Clock.Advance(TimeSpan.FromHours(2));
            await RunDispatcherOnceAsync();
            await WithDbAsync(async db =>
            {
                var o = await db.OutboxMessages.AsNoTracking().FirstAsync(x => x.Type == OutboxType.PAYMENT_REFUND && x.AggregateId == apptId);
                Assert.Equal(OutboxStatus.PENDING, o.Status);
                Assert.Equal(attempt, o.Attempts);
                Assert.Contains("RefundError", o.LastError);
            });
        }

        // Lượt 5: hết số lần thử -> outbox FAILED, refund FAILED
        Clock.Advance(TimeSpan.FromHours(2));
        await RunDispatcherOnceAsync();

        await WithDbAsync(async db =>
        {
            var o = await db.OutboxMessages.AsNoTracking().FirstAsync(x => x.Type == OutboxType.PAYMENT_REFUND && x.AggregateId == apptId);
            var refund = await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId);
            Assert.Equal(OutboxStatus.FAILED, o.Status);
            Assert.Equal(5, o.Attempts);
            Assert.Equal(RefundStatus.FAILED, refund.Status);
            Assert.NotNull(refund.LastError);
        });
    }

    [Fact]
    public async Task I15_Chay_dispatcher_hai_lan_voi_cung_yeu_cau_hoan_tien_cong_gateway_chi_mot_lan()
    {
        await IsolateOutboxAsync();
        var (apptId, _, _) = await CancelPaidAsync(TimeSpan.FromHours(48));

        // Hai thông điệp cùng trỏ tới một Refund (ví dụ do gửi lại)
        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId);
            db.OutboxMessages.Add(new HospitalBooking.Web.Models.Entities.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.PAYMENT_REFUND,
                AggregateId = apptId,
                Payload = "{\"RefundId\":" + refund.Id + "}",
                Status = OutboxStatus.PENDING,
                NextAttemptAt = Clock.UtcNow,
                CreatedAt = Clock.UtcNow
            });
            await db.SaveChangesAsync();
        });

        await RunDispatcherOnceAsync();
        await RunDispatcherOnceAsync();

        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptId);
            Assert.Equal(RefundStatus.SUCCESS, refund.Status);
            Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.Action == "REFUND_SUCCESS" && a.EntityId == refund.Id.ToString()));
        });
    }
}
