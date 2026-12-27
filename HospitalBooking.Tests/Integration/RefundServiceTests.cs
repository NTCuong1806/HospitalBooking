using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>Kiểm thử RefundService: gọi cổng hoàn tiền, đánh dấu thất bại, thử lại, hoàn thủ công, truy vấn.</summary>
public class RefundServiceTests : DbTestBase
{
    public RefundServiceTests(DbFixture fixture) : base(fixture) { }

    private async Task<T> WithRefundsAsync<T>(Func<RefundService, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<RefundService>());
    }

    private async Task WithRefundsAsync(Func<RefundService, Task> action)
    {
        await using var scope = Host.Scope();
        await action(scope.ServiceProvider.GetRequiredService<RefundService>());
    }

    /// <summary>Tạo lịch đã thanh toán và một yêu cầu hoàn tiền PENDING với tỷ lệ cho trước.</summary>
    private async Task<(int ApptId, int PaymentId, int RefundId, int PatientId)> NewRefundAsync(int percent, RefundReason reason = RefundReason.PATIENT_CANCEL)
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48), SlotQuota.ONLINE, 200000m));
        var (apptId, _, paymentId) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f, 200000m));
        var refundId = await WithDbAsync(async db =>
        {
            var r = new Refund
            {
                PaymentId = paymentId,
                AppointmentId = apptId,
                Amount = 200000m * percent / 100m,
                Percent = percent,
                Reason = reason,
                Status = RefundStatus.PENDING,
                CreatedAt = Clock.UtcNow
            };
            db.Refunds.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        });
        return (apptId, paymentId, refundId, f.PatientId);
    }

    [Fact]
    public async Task Goi_cong_hoan_tien_thanh_cong_cap_nhat_refund_va_payment()
    {
        var (_, paymentId, refundId, _) = await NewRefundAsync(100);

        var r = await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(refundId));

        Assert.True(r.Succeeded, r.ErrorMessage);
        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(x => x.Id == refundId);
            Assert.Equal(RefundStatus.SUCCESS, refund.Status);
            Assert.False(string.IsNullOrEmpty(refund.ProviderRefundId));
            Assert.Equal(1, refund.Attempts);
            Assert.Equal(PaymentStatus.REFUNDED, (await db.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId)).Status);
        });
    }

    [Fact]
    public async Task Hoan_50_phan_tram_dat_trang_thai_mot_phan_va_goi_lai_khong_hoan_them()
    {
        var (_, paymentId, refundId, _) = await NewRefundAsync(50);

        await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(refundId));
        var again = await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(refundId));

        Assert.True(again.Succeeded);
        Assert.Contains("trước đó", again.SuccessMessage);
        await WithDbAsync(async db =>
            Assert.Equal(PaymentStatus.PARTIALLY_REFUNDED, (await db.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId)).Status));
    }

    [Fact]
    public async Task Cong_tu_choi_thi_ghi_loi_tang_so_lan_thu_va_giu_trang_thai_PENDING()
    {
        var (_, _, refundId, _) = await NewRefundAsync(100);
        Host.Get<SimulationSettings>().PaymentMode = "RefundError";

        var r = await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(refundId));

        Assert.False(r.Succeeded);
        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(x => x.Id == refundId);
            Assert.Equal(RefundStatus.PENDING, refund.Status);
            Assert.Equal(1, refund.Attempts);
            Assert.Contains("RefundError", refund.LastError ?? "");
        });
    }

    [Fact]
    public async Task Khong_tim_thay_yeu_cau_thi_bao_loi()
    {
        var r = await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(-1));
        Assert.False(r.Succeeded);
    }

    [Fact]
    public async Task Danh_dau_that_bai_vinh_vien_nhung_khong_ghi_de_yeu_cau_da_thanh_cong()
    {
        var (_, _, pending, _) = await NewRefundAsync(100);
        var (_, _, done, _) = await NewRefundAsync(100);
        await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(done));

        await WithRefundsAsync(async s =>
        {
            await s.MarkRefundFailedPermanentlyAsync(pending, "Hết số lần thử");
            await s.MarkRefundFailedPermanentlyAsync(done, "Không được ghi đè");
            return 0;
        });

        await WithDbAsync(async db =>
        {
            var p = await db.Refunds.AsNoTracking().FirstAsync(x => x.Id == pending);
            var d = await db.Refunds.AsNoTracking().FirstAsync(x => x.Id == done);
            Assert.Equal(RefundStatus.FAILED, p.Status);
            Assert.Equal("Hết số lần thử", p.LastError);
            Assert.Equal(RefundStatus.SUCCESS, d.Status);
        });
    }

    [Fact]
    public async Task Thu_lai_dua_ve_hang_doi_va_khong_thu_lai_khi_da_thanh_cong()
    {
        var (_, _, refundId, _) = await NewRefundAsync(100);
        await WithRefundsAsync(s => s.MarkRefundFailedPermanentlyAsync(refundId, "lỗi cũ"));

        var retry = await WithRefundsAsync(s => s.RetryAsync(refundId, "admin"));
        var missing = await WithRefundsAsync(s => s.RetryAsync(-1, "admin"));

        Assert.True(retry.Succeeded, retry.ErrorMessage);
        Assert.False(missing.Succeeded);
        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(x => x.Id == refundId);
            Assert.Equal(RefundStatus.PENDING, refund.Status);
            Assert.Null(refund.LastError);
            Assert.True(await db.OutboxMessages.AnyAsync(o => o.Type == OutboxType.PAYMENT_REFUND && o.AggregateId == refund.AppointmentId && o.Status == OutboxStatus.PENDING));
        });

        await WithRefundsAsync(s => s.ExecuteGatewayRefundAsync(refundId));
        var afterSuccess = await WithRefundsAsync(s => s.RetryAsync(refundId, "admin"));
        Assert.False(afterSuccess.Succeeded);
    }

    [Fact]
    public async Task Hoan_thu_cong_can_ghi_chu_va_cap_nhat_trang_thai()
    {
        var (_, paymentId, refundId, _) = await NewRefundAsync(50);

        var noNote = await WithRefundsAsync(s => s.MarkManualRefundedAsync(refundId, "   ", "admin"));
        var ok = await WithRefundsAsync(s => s.MarkManualRefundedAsync(refundId, " Đã chuyển khoản ", "admin"));
        var twice = await WithRefundsAsync(s => s.MarkManualRefundedAsync(refundId, "lần 2", "admin"));
        var missing = await WithRefundsAsync(s => s.MarkManualRefundedAsync(-1, "x", "admin"));

        Assert.False(noNote.Succeeded);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
        Assert.False(twice.Succeeded);
        Assert.False(missing.Succeeded);
        await WithDbAsync(async db =>
        {
            var refund = await db.Refunds.AsNoTracking().FirstAsync(x => x.Id == refundId);
            Assert.Equal(RefundStatus.SUCCESS, refund.Status);
            Assert.Equal($"MANUAL-{refundId}", refund.ProviderRefundId);
            Assert.Equal("Đã chuyển khoản", refund.LastError);
            Assert.Equal(PaymentStatus.PARTIALLY_REFUNDED, (await db.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId)).Status);
        });
    }

    [Fact]
    public async Task Truy_van_theo_benh_nhan_va_phan_trang()
    {
        var (_, _, refundId, patientId) = await NewRefundAsync(100, RefundReason.HOSPITAL_CANCEL);

        var byPatient = await WithRefundsAsync(s => s.GetByPatientIdAsync(patientId));
        var paged = await WithRefundsAsync(s => s.GetPagedAsync(RefundStatus.PENDING, RefundReason.HOSPITAL_CANCEL, null, null, 1, 5));

        Assert.Contains(byPatient, r => r.Id == refundId);
        Assert.Contains(paged.Items, r => r.Id == refundId);
    }

    [Fact]
    public async Task Danh_dau_that_bai_voi_ma_khong_ton_tai_khong_loi_va_hoan_thu_cong_100_phan_tram_thanh_REFUNDED()
    {
        await WithRefundsAsync(s => s.MarkRefundFailedPermanentlyAsync(-1, "không có"));
        var (_, paymentId, refundId, _) = await NewRefundAsync(100);

        var r = await WithRefundsAsync(s => s.MarkManualRefundedAsync(refundId, "Đã trả tiền mặt", "admin"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        await WithDbAsync(async db =>
            Assert.Equal(PaymentStatus.REFUNDED, (await db.Payments.AsNoTracking().FirstAsync(p => p.Id == paymentId)).Status));
    }
}
