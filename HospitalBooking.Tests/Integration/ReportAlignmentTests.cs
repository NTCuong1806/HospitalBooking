using System.Reflection;
using System.Text.Json;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>I25–I33: kiosk bỏ dở, thông báo bác sĩ nghỉ và hoàn tiền, báo nghỉ theo ca, hồ sơ chưa hoàn thiện, liên kết tài khoản bác sĩ, SMS lỗi, nhắc lịch.</summary>
public class ReportAlignmentTests : DbTestBase
{
    private static readonly MethodInfo ProcessBatch =
        typeof(OutboxDispatcher).GetMethod("ProcessBatchAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

    public ReportAlignmentTests(DbFixture fixture) : base(fixture) { }

    private Task<SlotFixture> NewSlotAsync(int hours = 48) => WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(hours)));

    private Task<Appointment> HoldAsync(int slotId, string userId, int patientId, Channel channel) => WithScopeAsync(async sp =>
    {
        var r = await sp.GetRequiredService<BookingService>().StartHoldAsync(slotId, userId, patientId, channel);
        Assert.True(r.Succeeded, r.ErrorMessage);
        return r.Data!;
    });

    private Task<List<OutboxMessage>> SmsAsync(int apptId, string kind) => WithDbAsync(db => db.OutboxMessages.AsNoTracking()
        .Where(o => o.Type == OutboxType.SMS && o.AggregateId == apptId && o.Payload.Contains("\"" + kind + "\"")).ToListAsync());

    private Task<T> WithHisAsync<T>(Func<HisSyncService, Task<T>> action) => WithScopeAsync(sp => action(sp.GetRequiredService<HisSyncService>()));

    private Task<SlotStatus> SlotStatusAsync(int slotId) => WithDbAsync(db => db.TimeSlots.Where(s => s.Id == slotId).Select(s => s.Status).SingleAsync());

    private Task<string> CallbackAsync(string code, string userId) => WithScopeAsync(async sp =>
    {
        var payments = sp.GetRequiredService<PaymentService>();
        var created = await payments.CreatePaymentAsync(code, userId, "http://x/return");
        Assert.True(created.Succeeded, created.ErrorMessage);
        return created.Data.Payment.OrderCode;
    });

    private Task PayAsync(string orderCode, decimal amount) => WithScopeAsync(async sp =>
    {
        var payload = new PaymentCallbackPayload(orderCode, "TXN-" + orderCode, amount, "SUCCESS", Clock.UtcNow);
        var raw = JsonSerializer.Serialize(payload);
        var signature = sp.GetRequiredService<IPaymentGateway>().ComputeSignature(raw);
        var (status, _) = await sp.GetRequiredService<PaymentService>().HandleCallbackAsync(raw, signature, payload);
        Assert.Equal(200, status);
        return status;
    });

    [Fact]
    public async Task I25_Phien_kiosk_ket_thuc_chi_nha_khung_giu_tu_kiosk_va_tien_tra_muon_duoc_hoan()
    {
        var (kiosk, web) = (await NewSlotAsync(), await NewSlotAsync(50));
        var user = "kiosk-" + Guid.NewGuid().ToString("N")[..6];
        var kioskAppt = await HoldAsync(kiosk.SlotId, user, kiosk.PatientId, Channel.KIOSK);
        await HoldAsync(web.SlotId, user, web.PatientId, Channel.WEB);
        var order = await CallbackAsync(kioskAppt.Code, user); // đang ở trang thanh toán thì bỏ đi

        Assert.Equal(1, await WithScopeAsync(sp => sp.GetRequiredService<BookingService>().ReleaseKioskHoldsAsync(user)));

        Assert.Equal(SlotStatus.AVAILABLE, await SlotStatusAsync(kiosk.SlotId));
        Assert.Equal(SlotStatus.HELD, await SlotStatusAsync(web.SlotId));
        Assert.Equal(1, await WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "SLOT_RELEASED" && a.EntityId == kioskAppt.Code)));

        await PayAsync(order, 200000m);
        var refund = await WithDbAsync(db => db.Refunds.AsNoTracking().SingleAsync(r => r.AppointmentId == kioskAppt.Id));
        Assert.Equal(100, refund.Percent);
    }

    [Fact]
    public async Task I26_Bac_si_nghi_khong_tu_huy_thi_nguoi_benh_nhan_SMS_mot_lan_va_khong_bi_nhac_lich()
    {
        var f = await NewSlotAsync(20);
        var (apptId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var heldSlot = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(21)));
        var held = await HoldAsync(heldSlot, "u-i26", f.OtherPatientId, Channel.WEB);
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));

        for (int i = 0; i < 2; i++) // bác sĩ gửi báo nghỉ hai lần
            Assert.True((await WithHisAsync(h => h.HandleDoctorAbsenceAsync(f.DoctorId, day, day.AddDays(1), false, "Ốm", "bs"))).Succeeded);

        Assert.Single(await SmsAsync(apptId, "DOCTOR_ABSENCE"));
        Assert.Empty(await SmsAsync(held.Id, "DOCTOR_ABSENCE")); // mới giữ chỗ, chưa phải lịch hẹn đã đặt
        var toRemind = await WithScopeAsync(sp => sp.GetRequiredService<IAppointmentRepository>()
            .GetUpcomingConfirmedForReminderAsync(Clock.UtcNow, Clock.UtcNow.AddHours(24)));
        Assert.DoesNotContain(toRemind, a => a.Id == apptId);
    }

    [Fact]
    public async Task I27_Bao_nghi_mot_ca_xem_truoc_dung_so_lich_va_ca_khac_giu_nguyen()
    {
        var f = await NewSlotAsync();
        var (apptId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));
        var other = await WithScopeAsync(sp => sp.GetRequiredService<CatalogService>()
            .CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(14, 0), new TimeOnly(15, 0), 20, true, "admin"));
        Assert.True(other.Succeeded, other.ErrorMessage);

        var preview = await WithHisAsync(h => h.PreviewDoctorShiftAbsenceAsync(f.DoctorId, f.ScheduleId));
        Assert.Equal((1, 1), preview.Data);
        Assert.Equal((4, 1), (await WithHisAsync(h => h.PreviewDoctorAbsenceAsync(f.DoctorId, day, day))).Data);
        Assert.Equal(SlotStatus.BOOKED, await SlotStatusAsync(f.SlotId));

        var done = await WithHisAsync(h => h.HandleDoctorShiftAbsenceAsync(f.DoctorId, f.ScheduleId, true, "Bận", "bs"));

        Assert.Equal(preview.Data, done.Data);
        Assert.Equal(SlotStatus.BLOCKED, await SlotStatusAsync(f.SlotId));
        Assert.Equal(AppointmentStatus.CANCELLED, await WithDbAsync(db => db.Appointments.Where(a => a.Id == apptId).Select(a => a.Status).SingleAsync()));
        Assert.Equal(3, await WithDbAsync(db => db.TimeSlots.CountAsync(s => s.WorkScheduleId == other.Data!.Id && s.Status == SlotStatus.AVAILABLE)));

        var stranger = await NewSlotAsync();
        Assert.False((await WithHisAsync(h => h.HandleDoctorShiftAbsenceAsync(stranger.DoctorId, f.ScheduleId, true, null, "bs"))).Succeeded);
    }

    [Fact]
    public async Task I28_Bao_nghi_trong_ngay_khong_huy_lich_da_qua_gio_kham()
    {
        var f = await NewSlotAsync(1);
        var (pastId, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));
        Clock.Advance(TimeSpan.FromHours(2));

        var r = await WithHisAsync(h => h.HandleDoctorAbsenceAsync(f.DoctorId, day, day, true, "Ốm", "bs"));

        Assert.Equal((0, 0), r.Data);
        Assert.Equal(AppointmentStatus.CONFIRMED, await WithDbAsync(db => db.Appointments.Where(a => a.Id == pastId).Select(a => a.Status).SingleAsync()));
        Assert.False((await WithHisAsync(h => h.PreviewDoctorAbsenceAsync(f.DoctorId, day.AddDays(-1), day.AddDays(-1)))).Succeeded);
    }

    [Theory]
    [InlineData(false)] // cổng thanh toán hoàn tự động
    [InlineData(true)]  // nhân viên đánh dấu đã hoàn thủ công
    public async Task I29_Mat_cho_do_tra_tien_muon_va_khi_hoan_tien_xong_deu_co_SMS(bool manual)
    {
        var f = await NewSlotAsync();
        var appt = await HoldAsync(f.SlotId, "u-i29", f.PatientId, Channel.WEB);
        var order = await CallbackAsync(appt.Code, "u-i29");
        Clock.Advance(TimeSpan.FromMinutes(11));
        await WithDbAsync(db => db.TimeSlots.Where(s => s.Id == f.SlotId).ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, SlotStatus.BOOKED)));
        await PayAsync(order, 200000m);

        Assert.Contains("200.000 VND", Assert.Single(await SmsAsync(appt.Id, "LATE_PAYMENT")).Payload);
        Assert.Empty(await SmsAsync(appt.Id, "REFUND")); // chưa hoàn thì chưa báo đã hoàn

        var refundId = await WithDbAsync(db => db.Refunds.Where(r => r.AppointmentId == appt.Id).Select(r => r.Id).SingleAsync());
        for (int i = 0; i < 2; i++) // gọi lại lần hai không gửi thêm tin
            await WithScopeAsync(sp => manual
                ? sp.GetRequiredService<RefundService>().MarkManualRefundedAsync(refundId, "Đã chuyển khoản", "staff")
                : sp.GetRequiredService<RefundService>().ExecuteGatewayRefundAsync(refundId));

        Assert.Contains("(100%)", Assert.Single(await SmsAsync(appt.Id, "REFUND")).Payload);
    }

    [Fact]
    public async Task I30_Ho_so_chua_hoan_thien_khong_giu_duoc_cho_va_so_dien_thoai_trung_bi_phat_hien()
    {
        var f = await NewSlotAsync();
        var user = await AddUserAsync(null);
        var phone = "0666" + Random.Shared.Next(100000, 999999);
        Assert.False(await WithScopeAsync(sp => sp.GetRequiredService<PatientService>().PhoneHasAccountAsync(phone)));
        await WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<PatientService>().CreateInitialProfileAsync(user, "NB mới", phone, "a@t.local");
            return true;
        });
        Assert.True(await WithScopeAsync(sp => sp.GetRequiredService<PatientService>().PhoneHasAccountAsync($" {phone} ")));

        Task<ServiceOutcome> TryHoldAsync() => WithScopeAsync(async sp =>
        {
            var r = await sp.GetRequiredService<BookingService>().StartHoldAsync(f.SlotId, user, null, Channel.WEB);
            return new ServiceOutcome(r.Succeeded, r.ErrorMessage);
        });
        Assert.Equal(new ServiceOutcome(false, PatientService.IncompleteProfileMessage), await TryHoldAsync());
        Assert.Equal(SlotStatus.AVAILABLE, await SlotStatusAsync(f.SlotId));

        await WithScopeAsync(async sp =>
        {
            var patients = sp.GetRequiredService<PatientService>();
            var profile = (await patients.GetByUserIdAsync(user))!;
            return await patients.UpdateProfileAsync(profile.Id, "NB mới", new DateOnly(1990, 1, 1), Gender.F, phone, null, null, null, user);
        });
        Assert.True((await TryHoldAsync()).Succeeded);
    }

    private sealed record ServiceOutcome(bool Succeeded, string? Error);

    [Fact]
    public async Task I31_Lien_ket_tai_khoan_bac_si_chi_nhan_tai_khoan_Doctor_chua_ai_dung()
    {
        var (a, b) = (await NewSlotAsync(), await NewSlotAsync());
        var account = await AddUserAsync("Doctor");
        var patientAccount = await AddUserAsync("Patient");
        Task<bool> LinkAsync(SlotFixture f, string? userId) => WithScopeAsync(async sp =>
            (await sp.GetRequiredService<CatalogService>().UpdateDoctorAsync(f.DoctorId, f.SpecialtyId, "BS", "BS", null, null, null, true, userId, "admin")).Succeeded);

        Assert.False(await LinkAsync(a, patientAccount));
        Assert.True(await LinkAsync(a, account));
        Assert.False(await LinkAsync(b, account)); // đã thuộc bác sĩ khác
        Assert.True(await LinkAsync(a, account));  // lưu lại chính liên kết hiện có
        Assert.Equal(a.DoctorId, (await WithScopeAsync(sp => sp.GetRequiredService<CatalogService>().GetDoctorByUserIdAsync(account)))!.Id);

        Assert.True(await LinkAsync(a, null)); // gỡ liên kết
        var created = await WithScopeAsync(sp => sp.GetRequiredService<CatalogService>()
            .CreateDoctorAsync(a.SpecialtyId, "BS mới", null, null, null, null, true, account, "admin"));
        Assert.Equal(account, created.Data!.UserId);
    }

    [Theory]
    [InlineData("Timeout", "timeout")]
    [InlineData("Error", "error")]
    public async Task I32_Cong_SMS_loi_dat_lich_van_thanh_cong_va_tin_duoc_gui_bu(string mode, string expectedError)
    {
        await WithDbAsync(db => db.OutboxMessages.ExecuteDeleteAsync());
        var f = await NewSlotAsync();
        Host.Get<SimulationSettings>().SmsMode = mode;
        var appt = await HoldAsync(f.SlotId, "u-i32", f.PatientId, Channel.WEB);
        await PayAsync(await CallbackAsync(appt.Code, "u-i32"), 200000m);
        Task DispatchAsync() => (Task)ProcessBatch.Invoke(Host.Get<OutboxDispatcher>(), [CancellationToken.None])!;

        await DispatchAsync();

        Assert.Equal(AppointmentStatus.CONFIRMED, await WithDbAsync(db => db.Appointments.Where(a => a.Id == appt.Id).Select(a => a.Status).SingleAsync()));
        var pending = Assert.Single(await SmsAsync(appt.Id, "CONFIRMATION"));
        Assert.Equal((OutboxStatus.PENDING, 1), (pending.Status, pending.Attempts));
        Assert.Contains(expectedError, pending.LastError);

        Host.Get<SimulationSettings>().SmsMode = "None";
        Clock.Advance(TimeSpan.FromMinutes(10));
        await DispatchAsync();
        Assert.Equal(OutboxStatus.SENT, Assert.Single(await SmsAsync(appt.Id, "CONFIRMATION")).Status);
    }

    /// <summary>Thêm tài khoản Identity tối thiểu, kèm vai trò nếu có (TestHost không đăng ký Identity).</summary>
    private Task<string> AddUserAsync(string? role) => WithDbAsync(async db =>
    {
        var email = Guid.NewGuid().ToString("N")[..10] + "@t.local";
        var user = new AppUser
        {
            UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(),
            FullName = "TK", IsActive = true, CreatedAt = Clock.UtcNow
        };
        db.Users.Add(user);
        if (role is not null)
        {
            var entity = await db.Roles.FirstOrDefaultAsync(r => r.Name == role);
            if (entity is null)
                db.Roles.Add(entity = new IdentityRole(role) { NormalizedName = role.ToUpperInvariant() });
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = entity.Id });
        }
        await db.SaveChangesAsync();
        return user.Id;
    });

    [Fact]
    public async Task I33_Nhac_lich_mot_lan_cho_lich_trong_24_gio_toi_va_bo_qua_lich_xa_hon_hoac_da_huy()
    {
        await WithDbAsync(db => db.Appointments.ExecuteUpdateAsync(x => x.SetProperty(a => a.Status, AppointmentStatus.CANCELLED)));
        async Task<int> ConfirmedAsync(int hours, AppointmentStatus status = AppointmentStatus.CONFIRMED)
        {
            var f = await NewSlotAsync(hours);
            var (id, _, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
            await WithDbAsync(db => db.Appointments.Where(a => a.Id == id).ExecuteUpdateAsync(x => x.SetProperty(a => a.Status, status)));
            return id;
        }
        var soon = await ConfirmedAsync(23);
        var later = await ConfirmedAsync(30);
        var cancelled = await ConfirmedAsync(20, AppointmentStatus.CANCELLED);
        var job = Host.Get<ReminderJob>();

        Assert.Equal(1, await job.EnqueueDueRemindersAsync());
        Assert.Equal(0, await job.EnqueueDueRemindersAsync()); // quét lại không nhắc lần hai
        Assert.Single(await SmsAsync(soon, "REMINDER"));
        Assert.Empty(await SmsAsync(later, "REMINDER"));
        Assert.Empty(await SmsAsync(cancelled, "REMINDER"));

        Clock.Advance(TimeSpan.FromHours(7)); // lịch xa hơn nay còn 23 giờ
        Assert.Equal(1, await job.EnqueueDueRemindersAsync());
        Assert.Single(await SmsAsync(later, "REMINDER"));
    }
}
