using System.Reflection;
using System.Text.Json;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I23–I24: nội dung tin đồng bộ HIS; SMS xác nhận được gửi trước hàng đợi SMS nhắc lịch.</summary>
public class OutboxContentTests : DbTestBase
{
    public OutboxContentTests(DbFixture fixture) : base(fixture) { }

    private async Task<JsonElement> LastHisPayloadAsync(int apptId, OutboxType type)
    {
        var payload = await WithDbAsync(db => db.OutboxMessages.AsNoTracking()
            .Where(o => o.AggregateId == apptId && o.Type == type).OrderByDescending(o => o.Id).Select(o => o.Payload).FirstAsync());
        return JsonDocument.Parse(payload).RootElement;
    }

    [Fact]
    public async Task I23_Tin_HIS_khi_xac_nhan_doi_huy_du_bac_si_phong_gio_kham_nguoi_benh()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var newSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(50)));
        var hisDoctor = "BS-" + Guid.NewGuid().ToString("N")[..8];
        var hisPatient = "BN-" + Guid.NewGuid().ToString("N")[..8];
        await WithDbAsync(async db =>
        {
            (await db.Doctors.FirstAsync(d => d.Id == f.DoctorId)).HisDoctorCode = hisDoctor;
            var patient = await db.Patients.FirstAsync(p => p.Id == f.PatientId);
            patient.HisPatientCode = hisPatient;
            patient.NationalIdEncrypted = "bi-mat";
            await db.SaveChangesAsync();
        });

        var (apptId, code) = await WithScopeAsync(async sp =>
        {
            var booking = sp.GetRequiredService<BookingService>();
            var held = await booking.StartHoldAsync(f.SlotId, "staff", f.PatientId, Channel.COUNTER);
            Assert.True(held.Succeeded, held.ErrorMessage);
            Assert.True((await booking.ConfirmCashAtCounterAsync(held.Data!.Code, "staff")).Succeeded);
            return (held.Data.Id, held.Data.Code);
        });
        var confirm = await LastHisPayloadAsync(apptId, OutboxType.HIS_APPOINTMENT);

        Assert.True((await WithScopeAsync(sp => sp.GetRequiredService<BookingService>().RescheduleAsync(code, newSlot, "staff", true))).Succeeded);
        var reschedule = await LastHisPayloadAsync(apptId, OutboxType.HIS_APPOINTMENT);

        Assert.True((await WithScopeAsync(sp => sp.GetRequiredService<BookingService>().CancelAsync(code, CancelSource.PATIENT, "Bận", "u"))).Succeeded);
        var cancel = await LastHisPayloadAsync(apptId, OutboxType.HIS_CANCEL);

        string VnIso(int hours) => ((IClock)Clock).ToVnTime(TestData.TruncateToMinute(Clock.UtcNow.AddHours(hours))).ToString("yyyy-MM-dd'T'HH:mm:ss") + "+07:00";
        foreach (var (p, action, start) in new[] { (confirm, "CONFIRM", VnIso(48)), (reschedule, "RESCHEDULE", VnIso(50)), (cancel, "CANCEL", VnIso(50)) })
        {
            Assert.Equal(action, p.GetProperty("Action").GetString());
            Assert.Equal(code, p.GetProperty("Code").GetString());
            Assert.Equal(start, p.GetProperty("StartAt").GetString());
            Assert.Equal(hisDoctor, p.GetProperty("Doctor").GetProperty("HisDoctorCode").GetString());
            Assert.StartsWith("R", p.GetProperty("Room").GetString());
            Assert.Equal(hisPatient, p.GetProperty("Patient").GetProperty("HisPatientCode").GetString());
            Assert.StartsWith("NB ", p.GetProperty("Patient").GetProperty("FullName").GetString());
            Assert.DoesNotContain("bi-mat", p.GetRawText()); // không gửi CCCD
        }
        Assert.StartsWith("CASH-", confirm.GetProperty("OrderCode").GetString());
        Assert.Equal("PATIENT", cancel.GetProperty("CancelSource").GetString());
    }

    [Fact]
    public async Task I24_SMS_xac_nhan_duoc_gui_truoc_hang_tram_SMS_nhac_lich()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        await WithScopeAsync(async sp =>
        {
            var notifications = sp.GetRequiredService<NotificationService>();
            var uow = sp.GetRequiredService<IUnitOfWork>();
            var appt = (await sp.GetRequiredService<IAppointmentRepository>().GetByIdAsync(apptId))!;
            for (int i = 0; i < 100; i++)
                await notifications.EnqueueReminderAsync(appt, "0900000000", f.StartUtc, "BS A");
            await uow.SaveChangesAsync();
            await notifications.EnqueueConfirmationAsync(appt, "0900000000", "NB", f.StartUtc, "BS A");
            return await uow.SaveChangesAsync();
        });

        var processBatch = typeof(OutboxDispatcher).GetMethod("ProcessBatchAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        await (Task)processBatch.Invoke(Host.Get<OutboxDispatcher>(), new object[] { CancellationToken.None })!;

        await WithDbAsync(async db =>
        {
            var sms = await db.OutboxMessages.AsNoTracking().Where(o => o.AggregateId == apptId && o.Type == OutboxType.SMS).ToListAsync();
            Assert.Equal(OutboxStatus.SENT, Assert.Single(sms, o => o.Payload.Contains("CONFIRMATION")).Status);
            Assert.Contains(sms, o => o.Payload.Contains("REMINDER") && o.Status == OutboxStatus.PENDING);
        });
    }
}
