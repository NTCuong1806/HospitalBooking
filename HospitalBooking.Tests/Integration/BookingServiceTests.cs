using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>Kiểm thử các nhánh từ chối và thành công của BookingService: giữ chỗ, cập nhật/hủy giữ chỗ, đổi lịch, thu tiền tại quầy.</summary>
public class BookingServiceTests : DbTestBase
{
    public BookingServiceTests(DbFixture fixture) : base(fixture) { }

    private async Task<T> WithBookingAsync<T>(Func<BookingService, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<BookingService>());
    }

    private async Task<string> HoldAsync(SlotFixture f, int patientId, Channel channel = Channel.WEB, string? userId = null)
    {
        var r = await WithBookingAsync(b => b.StartHoldAsync(f.SlotId, userId ?? "u-" + Guid.NewGuid().ToString("N")[..6], patientId, channel));
        Assert.True(r.Succeeded, r.ErrorMessage);
        return r.Data!.Code;
    }

    /// <summary>Tạo thêm một khung giờ trong cùng bộ dữ liệu, cùng thời điểm bắt đầu với khung gốc (để thử trùng lịch).</summary>
    private async Task<SlotFixture> SecondFixtureAsync(TimeSpan offset)
        => await WithDbAsync(db => TestData.CreateAsync(db, Clock, offset));

    [Fact]
    public async Task Giu_cho_khung_khong_ton_tai_hoac_da_qua_bi_tu_choi()
    {
        var past = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(-1)));

        var missing = await WithBookingAsync(b => b.StartHoldAsync(-1, "u", null, Channel.WEB));
        var expired = await WithBookingAsync(b => b.StartHoldAsync(past.SlotId, "u", past.PatientId, Channel.WEB));

        Assert.False(missing.Succeeded);
        Assert.False(expired.Succeeded);
        Assert.Contains("đã qua", expired.ErrorMessage);
    }

    [Fact]
    public async Task Khung_chi_quay_tai_quay_bi_tu_choi_khi_dat_online_va_duoc_nhan_tai_quay()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48), SlotQuota.SHARED));

        var online = await WithBookingAsync(b => b.StartHoldAsync(f.SlotId, "u", f.PatientId, Channel.WEB));
        var counter = await WithBookingAsync(b => b.StartHoldAsync(f.SlotId, "u", f.PatientId, Channel.COUNTER));

        Assert.False(online.Succeeded);
        Assert.Contains("tại quầy", online.ErrorMessage);
        Assert.True(counter.Succeeded, counter.ErrorMessage);
    }

    [Fact]
    public async Task Khong_co_ho_so_nguoi_benh_thi_tu_choi_va_tra_cuu_theo_tai_khoan()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var noProfile = await WithBookingAsync(b => b.StartHoldAsync(f.SlotId, "no-profile-user", -1, Channel.WEB));

        // Hồ sơ gắn với tài khoản: giữ chỗ không truyền patientId phải tìm hồ sơ theo userId
        var userId = await WithDbAsync(async db =>
        {
            var id = Guid.NewGuid().ToString();
            db.Users.Add(new HospitalBooking.Web.Models.Entities.AppUser
            {
                Id = id, UserName = id + "@t.local", NormalizedUserName = (id + "@t.local").ToUpperInvariant(),
                Email = id + "@t.local", NormalizedEmail = (id + "@t.local").ToUpperInvariant(),
                FullName = "NB", IsActive = true, CreatedAt = Clock.UtcNow
            });
            db.Patients.Add(new Patient { UserId = id, FullName = "NB tài khoản", DateOfBirth = new DateOnly(1990, 1, 1), Gender = Gender.M, Phone = "0911000111" });
            await db.SaveChangesAsync();
            return id;
        });
        var byUser = await WithBookingAsync(b => b.StartHoldAsync(f.SlotId, userId, null, Channel.WEB));

        Assert.False(noProfile.Succeeded);
        Assert.Contains("hồ sơ", noProfile.ErrorMessage);
        Assert.True(byUser.Succeeded, byUser.ErrorMessage);
    }

    [Fact]
    public async Task Trung_khoang_thoi_gian_voi_lich_dang_hieu_luc_bi_tu_choi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var other = await SecondFixtureAsync(TimeSpan.FromHours(48)); // cùng thời điểm bắt đầu, bác sĩ khác
        await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, f.SlotId, f.PatientId, "pa"));

        var clash = await WithBookingAsync(b => b.StartHoldAsync(other.SlotId, "u", f.PatientId, Channel.WEB));

        Assert.False(clash.Succeeded);
        Assert.Contains("trùng", clash.ErrorMessage);
    }

    [Fact]
    public async Task Cap_nhat_ly_do_giu_cho_chi_khi_con_hieu_luc()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var code = await HoldAsync(f, f.PatientId);

        var missing = await WithBookingAsync(b => b.UpdateHoldDetailsAsync("KHONG-CO", "x", "u"));
        var ok = await WithBookingAsync(b => b.UpdateHoldDetailsAsync(code, "  Đau đầu  ", "u"));

        Assert.False(missing.Succeeded);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
        var stored = await WithDbAsync(db => db.Appointments.AsNoTracking().FirstAsync(a => a.Code == code));
        Assert.Equal("Đau đầu", stored.Reason);

        Clock.Advance(TimeSpan.FromMinutes(11)); // hết thời gian giữ 10 phút
        var expired = await WithBookingAsync(b => b.UpdateHoldDetailsAsync(code, "muộn", "u"));
        Assert.False(expired.Succeeded);
        Assert.Contains("hết", expired.ErrorMessage);
    }

    [Fact]
    public async Task Huy_giu_cho_giai_phong_khung_va_chi_ap_dung_cho_SLOT_HELD()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var code = await HoldAsync(f, f.PatientId);

        var missing = await WithBookingAsync(b => b.ReleaseHoldAsync("KHONG-CO", "u"));
        var release = await WithBookingAsync(b => b.ReleaseHoldAsync(code, "u"));
        var again = await WithBookingAsync(b => b.ReleaseHoldAsync(code, "u"));

        Assert.False(missing.Succeeded);
        Assert.True(release.Succeeded, release.ErrorMessage);
        Assert.False(again.Succeeded);
        await WithDbAsync(async db =>
        {
            Assert.Equal(AppointmentStatus.CANCELLED, (await db.Appointments.AsNoTracking().FirstAsync(a => a.Code == code)).Status);
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
        });
    }

    private async Task<int> SameSpecialtySlotAsync(SlotFixture f, TimeSpan offset, SlotQuota quota = SlotQuota.ONLINE)
        => await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, offset, quota));

    [Fact]
    public async Task Doi_lich_bi_tu_choi_khi_lich_chua_xac_nhan_het_luot_hoac_qua_gan_gio_kham()
    {
        // 1) Lịch đang giữ chỗ (chưa xác nhận)
        var f1 = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var code1 = await HoldAsync(f1, f1.PatientId);
        var target1 = await SameSpecialtySlotAsync(f1, TimeSpan.FromHours(72));
        var notConfirmed = await WithBookingAsync(b => b.RescheduleAsync(code1, target1, "u"));

        // 2) Đã đổi đủ số lần tối đa
        var f2 = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId2, code2, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f2));
        await WithDbAsync(async db =>
        {
            (await db.Appointments.FirstAsync(a => a.Id == apptId2)).RescheduleCount = 99;
            await db.SaveChangesAsync();
        });
        var target2 = await SameSpecialtySlotAsync(f2, TimeSpan.FromHours(72));
        var maxed = await WithBookingAsync(b => b.RescheduleAsync(code2, target2, "u"));

        // 3) Còn dưới 2 giờ trước giờ khám
        var f3 = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(1)));
        var (_, code3, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f3));
        var target3 = await SameSpecialtySlotAsync(f3, TimeSpan.FromHours(72));
        var tooClose = await WithBookingAsync(b => b.RescheduleAsync(code3, target3, "u"));

        Assert.False(notConfirmed.Succeeded);
        Assert.Contains("đã xác nhận", notConfirmed.ErrorMessage);
        Assert.False(maxed.Succeeded);
        Assert.Contains("tối đa", maxed.ErrorMessage);
        Assert.False(tooClose.Succeeded);
        Assert.Contains("giờ trước giờ khám", tooClose.ErrorMessage);
    }

    [Fact]
    public async Task Doi_lich_bi_tu_choi_khi_khung_moi_khong_hop_le()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (_, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));

        var missing = await WithBookingAsync(b => b.RescheduleAsync(code, -1, "u"));
        var past = await SameSpecialtySlotAsync(f, TimeSpan.FromHours(-2));
        var pastRes = await WithBookingAsync(b => b.RescheduleAsync(code, past, "u"));
        var shared = await SameSpecialtySlotAsync(f, TimeSpan.FromHours(72), SlotQuota.SHARED);
        var sharedRes = await WithBookingAsync(b => b.RescheduleAsync(code, shared, "u"));
        var sameSlot = await WithBookingAsync(b => b.RescheduleAsync(code, f.SlotId, "u"));
        var otherSpecialty = await SecondFixtureAsync(TimeSpan.FromHours(72));
        var otherRes = await WithBookingAsync(b => b.RescheduleAsync(code, otherSpecialty.SlotId, "u"));

        Assert.False(missing.Succeeded);
        Assert.Contains("khung giờ mới", missing.ErrorMessage);
        Assert.False(pastRes.Succeeded);
        Assert.Contains("đã qua", pastRes.ErrorMessage);
        Assert.False(sharedRes.Succeeded);
        Assert.Contains("tại quầy", sharedRes.ErrorMessage);
        Assert.False(sameSlot.Succeeded);
        Assert.Contains("khung giờ khác", sameSlot.ErrorMessage);
        Assert.False(otherRes.Succeeded);
        Assert.Contains("cùng chuyên khoa", otherRes.ErrorMessage);
    }

    [Fact]
    public async Task Doi_lich_bi_tu_choi_khi_khung_moi_dang_duoc_nguoi_khac_giu()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (_, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var target = await SameSpecialtySlotAsync(f, TimeSpan.FromHours(72));
        await WithDbAsync(async db =>
        {
            var slot = await db.TimeSlots.FirstAsync(s => s.Id == target);
            slot.Status = SlotStatus.HELD;
            slot.HeldByUserId = "nguoi-khac";
            slot.HeldUntil = Clock.UtcNow.AddMinutes(5);
            await db.SaveChangesAsync();
        });

        var r = await WithBookingAsync(b => b.RescheduleAsync(code, target, "u"));

        Assert.False(r.Succeeded);
        Assert.Contains("người khác giữ", r.ErrorMessage);
    }

    [Fact]
    public async Task Doi_lich_thanh_cong_chuyen_khung_va_tang_so_lan_doi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptId, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var target = await SameSpecialtySlotAsync(f, TimeSpan.FromHours(72));

        var r = await WithBookingAsync(b => b.RescheduleAsync(code, target, "u"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        Assert.Contains("Đã đổi lịch", r.SuccessMessage);
        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == apptId);
            Assert.Equal(target, appt.TimeSlotId);
            Assert.Equal(1, appt.RescheduleCount);
            Assert.Equal(SlotStatus.AVAILABLE, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
            Assert.Equal(SlotStatus.BOOKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == target)).Status);
        });
    }

    [Fact]
    public async Task Thu_tien_mat_tai_quay_xac_nhan_lich_va_ghi_thanh_toan()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48), SlotQuota.SHARED, 180000m));
        var code = await HoldAsync(f, f.PatientId, Channel.COUNTER, "staff");

        var missing = await WithBookingAsync(b => b.ConfirmCashAtCounterAsync("KHONG-CO", "staff"));
        var ok = await WithBookingAsync(b => b.ConfirmCashAtCounterAsync(code, "staff"));
        var again = await WithBookingAsync(b => b.ConfirmCashAtCounterAsync(code, "staff"));

        Assert.False(missing.Succeeded);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
        Assert.Contains("tiền mặt", ok.SuccessMessage);
        Assert.False(again.Succeeded);
        await WithDbAsync(async db =>
        {
            var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Code == code);
            var pay = await db.Payments.AsNoTracking().FirstAsync(p => p.AppointmentId == appt.Id);
            Assert.Equal(AppointmentStatus.CONFIRMED, appt.Status);
            Assert.Equal(PaymentStatus.SUCCESS, pay.Status);
            Assert.Equal(180000m, pay.Amount);
            Assert.StartsWith("CASH-", pay.OrderCode);
            Assert.Equal(SlotStatus.BOOKED, (await db.TimeSlots.AsNoTracking().FirstAsync(s => s.Id == f.SlotId)).Status);
        });
    }

    [Fact]
    public async Task Thu_tien_mat_that_bai_khi_giu_cho_het_han_hoac_khong_thuoc_nhan_vien()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48), SlotQuota.SHARED, 180000m));
        var notStaff = await HoldAsync(f, f.PatientId, Channel.COUNTER, "u-khac");
        var r1 = await WithBookingAsync(b => b.ConfirmCashAtCounterAsync(notStaff, "staff"));

        var f2 = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48), SlotQuota.SHARED, 180000m));
        var expiredCode = await HoldAsync(f2, f2.PatientId, Channel.COUNTER, "staff");
        Clock.Advance(TimeSpan.FromMinutes(11));
        var r2 = await WithBookingAsync(b => b.ConfirmCashAtCounterAsync(expiredCode, "staff"));

        Assert.False(r1.Succeeded);
        Assert.Contains("không còn được giữ", r1.ErrorMessage);
        Assert.False(r2.Succeeded);
        Assert.Contains("hết hạn", r2.ErrorMessage);
        await WithDbAsync(async db =>
        {
            foreach (var code in new[] { notStaff, expiredCode })
            {
                var appt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Code == code);
                Assert.Equal(AppointmentStatus.SLOT_HELD, appt.Status);
                Assert.False(await db.Payments.AnyAsync(p => p.AppointmentId == appt.Id));
            }
        });
    }

    [Fact]
    public async Task Huy_giu_cho_khong_ly_do_luu_ly_do_rong_va_nguon_bac_si_tao_hoan_tien_dung_ly_do()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var code = await HoldAsync(f, f.PatientId);
        var release = await WithBookingAsync(b => b.CancelAsync(code, CancelSource.PATIENT, null, "u"));
        Assert.True(release.Succeeded, release.ErrorMessage);

        var f2 = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (apptH, codeH, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f2));
        var hosp = await WithBookingAsync(b => b.CancelAsync(codeH, CancelSource.HOSPITAL, "Bác sĩ nghỉ", "admin"));
        Assert.True(hosp.Succeeded, hosp.ErrorMessage);

        var f3 = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (_, codeS, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f3));
        var staff = await WithBookingAsync(b => b.CancelAsync(codeS, CancelSource.STAFF, "Nhân viên hủy", "staff"));
        Assert.True(staff.Succeeded, staff.ErrorMessage);

        await WithDbAsync(async db =>
        {
            Assert.Equal(RefundReason.HOSPITAL_CANCEL, (await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == apptH)).Reason);
            var sAppt = await db.Appointments.AsNoTracking().FirstAsync(a => a.Code == codeS);
            Assert.Equal(RefundReason.STAFF_CANCEL, (await db.Refunds.AsNoTracking().FirstAsync(r => r.AppointmentId == sAppt.Id)).Reason);
        });
    }

    [Fact]
    public async Task Doi_lich_sang_khung_quay_tai_quay_duoc_phep_khi_bat_cho_phep_quota_chung()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var (_, code, _) = await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f));
        var shared = await SameSpecialtySlotAsync(f, TimeSpan.FromHours(72), SlotQuota.SHARED);

        var r = await WithBookingAsync(b => b.RescheduleAsync(code, shared, "u", allowSharedQuota: true));

        Assert.True(r.Succeeded, r.ErrorMessage);
    }
}
