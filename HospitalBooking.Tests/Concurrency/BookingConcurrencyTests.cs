using HospitalBooking.Web.Models.Common;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Concurrency;

/// <summary>C02, C03, C06, C07, C08: đặt, đổi, hủy và callback thanh toán đồng thời trên cùng một khung hoặc lịch.</summary>
public class BookingConcurrencyTests : DbTestBase
{
    public BookingConcurrencyTests(DbFixture fixture) : base(fixture) { }

    /// <summary>Chạy một thao tác; nếu SQL Server chọn thao tác làm nạn nhân deadlock (số lỗi 1205) thì coi như thất bại đã rollback.</summary>
    private static async Task<ServiceResult> SafeAsync(Task<ServiceResult> op)
    {
        try
        {
            return await op;
        }
        catch (Exception ex) when (IsDeadlockVictim(ex))
        {
            return ServiceResult.Fail("Bị SQL Server chọn làm nạn nhân deadlock và đã rollback.");
        }
    }

    private static bool IsDeadlockVictim(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is Microsoft.Data.SqlClient.SqlException sql && sql.Number == 1205)
                return true;
        return false;
    }

    [Fact]
    public async Task C02_Tran_100_yeu_cau_dat_lich_day_du_chi_mot_SLOT_HELD_va_khong_loi()
    {
        for (int round = 0; round < 20; round++)
        {
            var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
            var patientIds = await WithDbAsync(db => TestData.CreatePatientsAsync(db, 100));

            var tasks = patientIds.Select(async (pid, i) =>
            {
                await using var scope = Host.Scope();
                var booking = scope.ServiceProvider.GetRequiredService<BookingService>();
                return await booking.StartHoldAsync(f.SlotId, "user-c02-" + i, pid, Channel.WEB);
            });

            var results = await Task.WhenAll(tasks); // một ngoại lệ chưa bắt sẽ làm test thất bại (không có lỗi 500)

            Assert.Equal(1, results.Count(r => r.Succeeded));
            await WithDbAsync(async db =>
                Assert.Equal(1, await db.Appointments.CountAsync(a => a.TimeSlotId == f.SlotId && a.Status == AppointmentStatus.SLOT_HELD)));
        }
    }

    [Fact]
    public async Task C03_Hai_doi_lich_cung_nhac_mot_khung_moi_chi_mot_thanh_cong()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(72)));
        var newSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(96)));
        var (aId, codeA) = await WithDbAsync(async db =>
        {
            var old = await TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(73));
            return await TestData.CreateConfirmedOnSlotAsync(db, Clock, old, f.PatientId, "pa");
        });
        var (bId, codeB) = await WithDbAsync(async db =>
        {
            var old = await TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(74));
            return await TestData.CreateConfirmedOnSlotAsync(db, Clock, old, f.OtherPatientId, "pb");
        });

        var ra = WithScopeAsync(sp => sp.GetRequiredService<BookingService>().RescheduleAsync(codeA, newSlot, "pa"));
        var rb = WithScopeAsync(sp => sp.GetRequiredService<BookingService>().RescheduleAsync(codeB, newSlot, "pb"));
        var results = await Task.WhenAll(ra, rb);

        Assert.Equal(1, results.Count(r => r.Succeeded));
        await WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.Appointments.CountAsync(a => a.TimeSlotId == newSlot && a.Status == AppointmentStatus.CONFIRMED));
            Assert.Equal(SlotStatus.BOOKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == newSlot)).Status);
            _ = aId; _ = bId; _ = codeA; _ = codeB;
        });
    }

    [Fact]
    public async Task C06_Huy_va_doi_cung_mot_lich_chi_mot_thao_tac_thang_va_khong_tro_thanh_nua_huy_nua_doi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(72)));
        var newSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(96)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));

        var cancel = SafeAsync(WithScopeAsync(sp => sp.GetRequiredService<BookingService>().CancelAsync(code, CancelSource.PATIENT, null, "pa")));
        var resched = SafeAsync(WithScopeAsync(sp => sp.GetRequiredService<BookingService>().RescheduleAsync(code, newSlot, "pa")));
        var results = await Task.WhenAll(cancel, resched);

        // Hai thao tác có thể cùng thành công nếu chạy tuần tự: đổi lịch trước, rồi hủy chính lịch đã đổi
        // (lần thử lại sau deadlock của hủy đọc trạng thái mới nhất). Vì vậy kiểm tra trạng thái cuối cùng, không đếm số thành công.
        // Thao tác bị SQL Server chọn làm nạn nhân deadlock đã được rollback và thử lại theo RetryOnDeadlockAsync.

        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            var oldSlot = (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status;
            var nxt = (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == newSlot)).Status;

            if (appt.Status == AppointmentStatus.CANCELLED)
            {
                // Lịch đã hủy: hủy phải thành công (đơn thuần hoặc sau khi đã đổi lịch); không khung nào còn BOOKED, khung mới không được giữ treo
                Assert.True(results[0].Succeeded, "Lịch CANCELLED nhưng thao tác hủy không báo thành công.");
                Assert.NotEqual(SlotStatus.BOOKED, oldSlot);
                Assert.NotEqual(SlotStatus.BOOKED, nxt);
                Assert.NotEqual(SlotStatus.HELD, nxt);
            }
            else
            {
                // Lịch còn hiệu lực: hủy không được thành công, và đúng một khung BOOKED (khung cũ nếu chưa đổi, khung mới nếu đổi thành công)
                Assert.False(results[0].Succeeded, "Lịch còn CONFIRMED nhưng thao tác hủy báo thành công.");
                Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
                Assert.Equal(1, (oldSlot == SlotStatus.BOOKED ? 1 : 0) + (nxt == SlotStatus.BOOKED ? 1 : 0));
                Assert.NotEqual(SlotStatus.HELD, nxt);
            }
        });
    }

    [Fact]
    public async Task C07_Hai_yeu_cau_huy_cung_lich_da_thanh_toan_chi_tao_mot_hoan_tien()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));

        var results = await Task.WhenAll(
            WithScopeAsync(sp => sp.GetRequiredService<BookingService>().CancelAsync(code, CancelSource.PATIENT, null, "pa")),
            WithScopeAsync(sp => sp.GetRequiredService<BookingService>().CancelAsync(code, CancelSource.PATIENT, null, "pa")));

        Assert.Equal(1, results.Count(r => r.Succeeded));
        await WithDbAsync(async db =>
            Assert.Equal(1, await db.Refunds.CountAsync(r => r.AppointmentId == apptId)));
    }

    /// <summary>Cổng thanh toán gửi lại callback cùng lúc, hoặc callback đến đúng lúc tác vụ đối soát đang chạy: chỉ một lượt được xử lý.</summary>
    [Fact]
    public async Task C08_Nhieu_callback_cua_mot_giao_dich_den_cung_luc_chi_mot_luot_duoc_ghi_nhan()
    {
        for (int round = 0; round < 10; round++)
        {
            var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
            var (apptId, payment) = await WithScopeAsync(async sp =>
            {
                var hold = await sp.GetRequiredService<BookingService>().StartHoldAsync(f.SlotId, "user-c08", f.PatientId, Channel.WEB);
                var created = await sp.GetRequiredService<PaymentService>().CreatePaymentAsync(hold.Data!.Code, "user-c08", "http://x/return");
                return (hold.Data.Id, created.Data.Payment);
            });

            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => WithScopeAsync(sp =>
            {
                // Lượt cuối đóng vai tác vụ đối soát nên mang mã giao dịch khác
                var txn = i < 4 ? "TXN-C08-" + payment.OrderCode : "RECON-" + payment.OrderCode;
                var payload = new PaymentCallbackPayload(payment.OrderCode, txn, payment.Amount, "SUCCESS", Clock.UtcNow);
                return sp.GetRequiredService<PaymentService>().ProcessVerifiedOutcomeAsync(payload, "{}");
            })));

            Assert.All(results, r => Assert.Equal(200, r.HttpStatus));
            await WithDbAsync(async db =>
            {
                Assert.Equal(AppointmentStatus.CONFIRMED, (await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == apptId)).Status);
                Assert.Equal(PaymentStatus.SUCCESS, (await db.Payments.AsNoTracking().SingleAsync(p => p.AppointmentId == apptId)).Status);
                Assert.Equal(1, await db.OutboxMessages.CountAsync(o => o.AggregateId == apptId && o.Type == OutboxType.HIS_APPOINTMENT));
                Assert.False(await db.Refunds.AnyAsync(r => r.AppointmentId == apptId));
            });
        }
    }
}
