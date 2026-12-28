using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Http;

/// <summary>H10–H19: các luồng thao tác qua trang web của người bệnh, nhân viên tiếp nhận, bác sĩ, quản trị viên và HIS.</summary>
public class UserFlowHttpTests : IClassFixture<HttpFixture>
{
    private readonly HttpFixture _fx;

    public UserFlowHttpTests(HttpFixture fx) => _fx = fx;

    private async Task<T> WithDbAsync<T>(Func<BookingDbContext, IClock, Task<T>> action)
    {
        using var scope = _fx.Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<BookingDbContext>(), scope.ServiceProvider.GetRequiredService<IClock>());
    }

    /// <summary>Khung giờ trống lúc 8 giờ sáng, mặc định sau 20 ngày (giờ cố định để chạy test lúc nào cũng được).</summary>
    private Task<SlotFixture> NewSlotAsync(int days = 20) => WithDbAsync((db, clock) =>
    {
        var nowVn = clock.ToVnTime(clock.UtcNow);
        return TestData.CreateAsync(db, clock, nowVn.Date.AddDays(days).AddHours(8) - nowVn);
    });

    [Fact]
    public async Task H10_Ket_thuc_phien_kiosk_nha_khung_dang_giu_va_dang_xuat()
    {
        var f = await NewSlotAsync();
        var s = HttpSession.Anonymous(_fx);
        await s.GetAsync("/Kiosk");
        await s.LoginAsync("benhnhan3@demo.local");
        var held = await s.PostAsync("/Kiosk", "/Booking/Hold", ("slotId", f.SlotId.ToString()));
        Assert.Contains("/Booking/Confirm", held.Headers.Location?.ToString());
        Assert.Equal(SlotStatus.HELD, await WithDbAsync((db, _) => db.TimeSlots.Where(x => x.Id == f.SlotId).Select(x => x.Status).SingleAsync()));

        await s.PostAsync("/Kiosk", "/Kiosk/Reset");

        var (slot, appt) = await WithDbAsync(async (db, _) => (
            await db.TimeSlots.AsNoTracking().SingleAsync(x => x.Id == f.SlotId),
            await db.Appointments.AsNoTracking().SingleAsync(a => a.TimeSlotId == f.SlotId)));
        Assert.Equal(SlotStatus.AVAILABLE, slot.Status);
        Assert.Equal(Channel.KIOSK, appt.Channel);
        Assert.Equal(AppointmentStatus.CANCELLED, appt.Status);
        Assert.Equal(HttpStatusCode.Found, (await s.Client.GetAsync("/Appointment")).StatusCode); // đã đăng xuất
    }

    [Fact]
    public async Task H11_Dang_ky_trung_so_dien_thoai_bi_tu_choi_va_phai_hoan_thien_ho_so_moi_dat_duoc()
    {
        var f = await NewSlotAsync();
        var phone = "0777" + Random.Shared.Next(100000, 999999);
        Task<HttpResponseMessage> RegisterAsync(HttpSession session, string email) => session.PostAsync("/Account/Register", "/Account/Register",
            ("FullName", "Người Mới"), ("Email", email), ("Phone", phone), ("Password", "Demo@12345"), ("ConfirmPassword", "Demo@12345"));

        var s = HttpSession.Anonymous(_fx);
        Assert.Contains("/Patient/Profile", (await RegisterAsync(s, "moi1@t.local")).Headers.Location?.ToString());

        var duplicate = await RegisterAsync(HttpSession.Anonymous(_fx), "moi2@t.local");
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("Số điện thoại này đã được sử dụng.", await HttpSession.ReadAsync(duplicate));
        Assert.False(await WithDbAsync((db, _) => db.Users.AnyAsync(u => u.Email == "moi2@t.local")));

        var blocked = await s.PostAsync("/Patient/Profile", "/Booking/Hold", ("slotId", f.SlotId.ToString()));
        Assert.Contains("/Patient/Profile", blocked.Headers.Location?.ToString());

        // Bỏ trống ngày sinh và giới tính thì hồ sơ vẫn chưa hoàn thiện
        var missing = await s.PostAsync("/Patient/Profile", "/Patient/Profile", ("FullName", "Người Mới"), ("Phone", phone));
        Assert.Contains("Vui lòng chọn ngày sinh.", await HttpSession.ReadAsync(missing));

        var saved = await s.PostAsync("/Patient/Profile", "/Patient/Profile",
            ("FullName", "Người Mới"), ("Phone", phone), ("DateOfBirth", "1990-05-20"), ("Gender", "F"));
        Assert.Equal(HttpStatusCode.Found, saved.StatusCode);
        var held = await s.PostAsync("/Patient/Profile", "/Booking/Hold", ("slotId", f.SlotId.ToString()));
        Assert.Contains("/Booking/Confirm", held.Headers.Location?.ToString());
    }

    [Fact]
    public async Task H12_Bac_si_xem_truoc_so_lich_bi_anh_huong_roi_moi_xac_nhan_nghi_mot_ca()
    {
        // Gắn tài khoản bác sĩ mẫu với một bác sĩ mới có đúng một ca và một lịch hẹn
        var f = await NewSlotAsync();
        await WithDbAsync(async (db, clock) =>
        {
            await TestData.CreateConfirmedAsync(db, clock, f);
            var userId = await db.Users.Where(u => u.Email == "bacsi1@demo.local").Select(u => u.Id).SingleAsync();
            await db.Doctors.Where(d => d.UserId == userId).ExecuteUpdateAsync(x => x.SetProperty(d => d.UserId, (string?)null));
            return await db.Doctors.Where(d => d.Id == f.DoctorId).ExecuteUpdateAsync(x => x.SetProperty(d => d.UserId, userId));
        });
        Task<SlotStatus> SlotAsync() => WithDbAsync((db, _) => db.TimeSlots.Where(x => x.Id == f.SlotId).Select(x => x.Status).SingleAsync());
        var s = await HttpSession.LoginAsync(_fx, "bacsi1@demo.local");
        Assert.Contains($"<option value=\"{f.ScheduleId}\">", await s.GetAsync("/Doctor/Absence"));
        (string, string)[] form =
        [
            ("ByShift", "true"), ("WorkScheduleId", f.ScheduleId.ToString()), ("FromDate", "2026-01-01"), ("ToDate", "2026-01-01"),
            ("Reason", "Việc gia đình"), ("AutoCancelAndRefund", "false")
        ];

        var preview = await HttpSession.ReadAsync(await s.PostAsync("/Doctor/Absence", "/Doctor/Absence", form));
        Assert.Contains("<strong id=\"affected-count\">1</strong>", preview);
        Assert.Equal(SlotStatus.BOOKED, await SlotAsync()); // xem trước không thay đổi gì

        var confirmed = await s.PostAsync("/Doctor/Absence", "/Doctor/Absence", [.. form, ("confirm", "true")]);
        Assert.Equal(HttpStatusCode.Found, confirmed.StatusCode);
        Assert.Equal(SlotStatus.BLOCKED, await SlotAsync());
    }

    [Fact]
    public async Task H13_Loc_nhat_ky_va_outbox_khi_sang_trang_van_giu_bo_loc()
    {
        var action = "TEST_" + Guid.NewGuid().ToString("N")[..8];
        await WithDbAsync(async (db, clock) =>
        {
            db.AuditLogs.AddRange(Enumerable.Range(0, 51).Select(i => new AuditLog { At = clock.UtcNow, Action = action, EntityType = "Test", EntityId = i.ToString() }));
            db.AuditLogs.Add(new AuditLog { At = clock.UtcNow.AddDays(-10), Action = action, EntityType = "Test", EntityId = "cu" });
            return await db.SaveChangesAsync();
        });
        var today = await WithDbAsync((_, clock) => Task.FromResult(clock.VnToday.ToString("yyyy-MM-dd")));
        var s = await HttpSession.LoginAsync(_fx, "admin@demo.local");

        var first = await s.GetAsync($"/Admin/Operations/Audit?actionName={action}&fromDate={today}&toDate={today}");
        Assert.Equal(50, Regex.Matches(first, $"<td>{action}</td>").Count);
        Assert.DoesNotContain(">Trước</a>", first);
        var next = Regex.Match(first, "href=\"([^\"]+)\"[^>]*>Sau</a>").Groups[1].Value;
        var second = await s.GetAsync(next);
        Assert.Single(Regex.Matches(second, $"<td>{action}</td>")); // dòng của 10 ngày trước bị lọc ra
        Assert.DoesNotContain(">Sau</a>", second);

        var outbox = await s.GetAsync("/Admin/Operations/Outbox?status=FAILED&type=HIS_APPOINTMENT");
        Assert.Contains("<td>HIS_APPOINTMENT</td><td>FAILED</td>", outbox);
        Assert.DoesNotContain("<td>SENT</td>", outbox);
        Assert.DoesNotContain("<td>SMS</td>", outbox);

        // Bấm Gửi lại thì thông điệp lỗi quay về hàng chờ và có ghi nhật ký
        var id = Regex.Match(outbox, "name=\"id\" value=\"(\\d+)\"").Groups[1].Value;
        await s.PostAsync("/Admin/Operations/Outbox?status=FAILED", "/Admin/Operations/Retry", ("id", id));
        Assert.NotEqual(OutboxStatus.FAILED, await WithDbAsync((db, _) => db.OutboxMessages.Where(o => o.Id == long.Parse(id)).Select(o => o.Status).SingleAsync()));
        Assert.True(await WithDbAsync((db, _) => db.AuditLogs.AnyAsync(a => a.Action == "OUTBOX_RETRY" && a.EntityId == id)));
    }

    [Fact]
    public async Task H14_Nguoi_benh_loc_lich_hen_va_xem_lich_su_thanh_toan_hoan_tien_cua_minh()
    {
        var f = await NewSlotAsync();
        var (code, order) = await WithDbAsync(async (db, clock) =>
        {
            var userId = await db.Users.Where(u => u.Email == "benhnhan4@demo.local").Select(u => u.Id).SingleAsync();
            f = f with { PatientId = await db.Patients.Where(p => p.UserId == userId).Select(p => p.Id).SingleAsync() };
            var (_, c, paymentId) = await TestData.CreateConfirmedAsync(db, clock, f);
            return (c, await db.Payments.Where(p => p.Id == paymentId).Select(p => p.OrderCode).SingleAsync());
        });
        var day = await WithDbAsync((_, clock) => Task.FromResult(clock.ToVnTime(f.StartUtc).ToString("yyyy-MM-dd")));
        var s = await HttpSession.LoginAsync(_fx, "benhnhan4@demo.local");

        Assert.Contains(code, await s.GetAsync($"/Appointment?status=CONFIRMED&fromDate={day}&toDate={day}"));
        Assert.DoesNotContain(code, await s.GetAsync($"/Appointment?status=CANCELLED&fromDate={day}&toDate={day}"));
        Assert.Contains(order, await s.GetAsync("/Payment/History"));

        // Trang hủy cho biết trước mức hoàn, hủy xong thì khoản hoàn hiện trong lịch sử
        Assert.Contains("100%", await s.GetAsync("/Appointment/Cancel?code=" + code));
        await s.PostAsync("/Appointment/Cancel?code=" + code, "/Appointment/Cancel", ("Code", code), ("CancelReason", "Bận"));
        Assert.Contains(code, await s.GetAsync($"/Appointment?status=CANCELLED&fromDate={day}&toDate={day}"));
        Assert.Contains("<h3>Lịch sử hoàn tiền</h3>", await s.GetAsync("/Payment/History"));
        Assert.Contains(code, (await s.GetAsync("/Payment/History")).Split("<h3>Lịch sử hoàn tiền</h3>")[1]);
    }

    [Fact]
    public async Task H15_Nhan_vien_lap_ho_so_tim_nguoi_benh_dat_doi_va_huy_lich_ho()
    {
        var f = await NewSlotAsync();
        var newSlot = await WithDbAsync((db, clock) => TestData.AddSlotAsync(db, clock, f, f.StartUtc.AddHours(1) - clock.UtcNow, SlotQuota.SHARED));
        var tag = Random.Shared.Next(100000, 999999).ToString();
        var s = await HttpSession.LoginAsync(_fx, "letan@demo.local");

        var created = await s.PostAsync("/Staff/CreatePatient", "/Staff/CreatePatient",
            ("FullName", "Tại Quầy " + tag), ("DateOfBirth", "1980-01-01"), ("Gender", "M"), ("Phone", "0666" + tag),
            ("InsuranceNo", "BH" + tag), ("HisPatientCode", "HIS" + tag));
        Assert.Equal(HttpStatusCode.Found, created.StatusCode);
        foreach (var term in new[] { "Tại Quầy " + tag, "0666" + tag, "BH" + tag, "HIS" + tag })
            Assert.Contains("0666" + tag, (await s.GetAsync("/Staff/Patients?search=" + Uri.EscapeDataString(term))).Split("<table")[1]);
        var patientId = await WithDbAsync((db, _) => db.Patients.Where(p => p.Phone == "0666" + tag).Select(p => p.Id).SingleAsync());

        Task<Appointment> ApptAsync() => WithDbAsync((db, _) => db.Appointments.AsNoTracking().SingleAsync(a => a.PatientId == patientId));
        await s.PostAsync("/Staff/CreatePatient", "/Staff/HoldAndConfirmCounter", ("patientId", patientId.ToString()), ("slotId", f.SlotId.ToString()));
        var appt = await ApptAsync();
        Assert.Equal((AppointmentStatus.CONFIRMED, Channel.COUNTER), (appt.Status, appt.Channel));

        // Đổi hộ được sang khung thuộc hạn ngạch SHARED
        await s.PostAsync("/Staff/CreatePatient", "/Staff/Reschedule", ("code", appt.Code), ("newSlotId", newSlot.ToString()));
        Assert.Equal(newSlot, (await ApptAsync()).TimeSlotId);

        await s.PostAsync("/Staff/CreatePatient", "/Staff/CancelAppointment", ("code", appt.Code), ("cancelReason", "Người bệnh gọi điện"));
        Assert.Equal(AppointmentStatus.CANCELLED, (await ApptAsync()).Status);
        Assert.Equal(100, await WithDbAsync((db, _) => db.Refunds.Where(r => r.AppointmentId == appt.Id).Select(r => r.Percent).SingleAsync()));

        var staffId = await WithDbAsync((db, _) => db.Users.Where(u => u.Email == "letan@demo.local").Select(u => u.Id).SingleAsync());
        Assert.True(await WithDbAsync((db, _) => db.AuditLogs.AnyAsync(a => a.UserId == staffId && a.EntityId == appt.Code)));
    }

    [Fact]
    public async Task H16_Bac_si_xem_lich_theo_ngay_va_theo_tuan_kem_nguoi_benh_va_ly_do_kham()
    {
        var f = await NewSlotAsync();
        var (name, day) = await WithDbAsync(async (db, clock) =>
        {
            var (apptId, _, _) = await TestData.CreateConfirmedAsync(db, clock, f);
            await db.Appointments.Where(a => a.Id == apptId).ExecuteUpdateAsync(x => x.SetProperty(a => a.Reason, "Đau đầu kéo dài"));
            await db.Doctors.Where(d => d.UserId != null).ExecuteUpdateAsync(x => x.SetProperty(d => d.UserId, (string?)null));
            var userId = await db.Users.Where(u => u.Email == "bacsi1@demo.local").Select(u => u.Id).SingleAsync();
            await db.Doctors.Where(d => d.Id == f.DoctorId).ExecuteUpdateAsync(x => x.SetProperty(d => d.UserId, userId));
            return (await db.Patients.Where(p => p.Id == f.PatientId).Select(p => p.FullName).SingleAsync(), DateOnly.FromDateTime(clock.ToVnTime(f.StartUtc)));
        });
        var s = await HttpSession.LoginAsync(_fx, "bacsi1@demo.local");

        var daily = await s.GetAsync($"/Doctor/Schedule?date={day:yyyy-MM-dd}");
        Assert.Contains(name, daily);
        Assert.Contains("Đau đầu kéo dài", daily);
        Assert.DoesNotContain(name, await s.GetAsync($"/Doctor/Schedule?date={day.AddDays(-3):yyyy-MM-dd}"));
        Assert.Contains(name, await s.GetAsync($"/Doctor/Schedule?date={day.AddDays(-3):yyyy-MM-dd}&week=true"));
    }

    [Fact]
    public async Task H17_Quan_tri_tao_tai_khoan_noi_bo_doi_vai_tro_va_quyen_moi_co_hieu_luc()
    {
        var email = "noibo" + Random.Shared.Next(100000, 999999) + "@t.local";
        var admin = await HttpSession.LoginAsync(_fx, "admin@demo.local");
        (string, string)[] form = [("FullName", "Nội Bộ"), ("Email", email), ("Password", "Demo@12345"), ("ConfirmPassword", "Demo@12345")];

        await admin.PostAsync("/Admin/Users/Create", "/Admin/Users/Create", [.. form, ("Role", "Patient")]);
        Assert.False(await WithDbAsync((db, _) => db.Users.AnyAsync(u => u.Email == email))); // chỉ tạo được tài khoản nội bộ

        var created = await admin.PostAsync("/Admin/Users/Create", "/Admin/Users/Create", [.. form, ("Role", "Receptionist")]);
        Assert.Equal(HttpStatusCode.Found, created.StatusCode);
        var user = await HttpSession.LoginAsync(_fx, email);
        Assert.Equal(HttpStatusCode.OK, (await user.Client.GetAsync("/Staff/Patients")).StatusCode);

        var id = await WithDbAsync((db, _) => db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());
        await admin.PostAsync("/Admin/Users", "/Admin/Users/ChangeRole", ("id", id), ("role", "Doctor"));
        user = await HttpSession.LoginAsync(_fx, email);
        Assert.Equal(HttpStatusCode.Found, (await user.Client.GetAsync("/Staff/Patients")).StatusCode); // không còn quyền tiếp nhận
        Assert.True(await WithDbAsync((db, _) => db.AuditLogs.AnyAsync(a => a.Action == "USER_ROLE_CHANGED" && a.EntityId == id)));
    }

    [Theory]
    [InlineData("SUCCESS")]
    [InlineData("TIMEOUT")] // đã trả tiền nhưng callback không về tới, tác vụ đối soát hỏi lại cổng
    public async Task H19_Dat_lich_va_thanh_toan_tren_web_den_khi_lich_duoc_xac_nhan(string gatewayAction)
    {
        var f = await NewSlotAsync(gatewayAction == "SUCCESS" ? 21 : 22); // khác ngày để không trùng giờ khám của cùng người bệnh
        var s = HttpSession.Anonymous(_fx);
        await s.LoginAsync("benhnhan2@demo.local");
        var confirmPath = (await s.PostAsync("/Patient/Profile", "/Booking/Hold", ("slotId", f.SlotId.ToString()))).Headers.Location!.ToString();
        var code = await WithDbAsync((db, _) => db.Appointments.Where(a => a.TimeSlotId == f.SlotId).Select(a => a.Code).SingleAsync());
        var pay = await s.PostAsync(confirmPath, "/Booking/ProceedToPayment", ("Code", code), ("Reason", "Khám tổng quát"));
        var gatewayPath = (await s.Client.GetAsync(pay.Headers.Location)).Headers.Location!.ToString();
        var gateway = await s.GetAsync(gatewayPath);
        string Field(string name) => Regex.Match(gateway, $"name=\"{name}\" value=\"([^\"]*)\"").Groups[1].Value;
        var done = await s.PostAsync(gatewayPath, "/MockGateway/SimulateAction",
            ("orderCode", Field("orderCode")), ("amount", Field("amount")), ("returnUrl", Field("returnUrl")), ("actionType", gatewayAction));
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync(done.Headers.Location)).StatusCode);

        Task<AppointmentStatus> StatusAsync() => WithDbAsync((db, _) => db.Appointments.Where(a => a.Code == code).Select(a => a.Status).SingleAsync());
        if (gatewayAction == "TIMEOUT")
        {
            Assert.Equal(AppointmentStatus.SLOT_HELD, await StatusAsync());
            await WithDbAsync((db, _) => db.Payments.Where(p => p.Appointment!.Code == code)
                .ExecuteUpdateAsync(x => x.SetProperty(p => p.CreatedAt, p => p.CreatedAt.AddMinutes(-3))));
            using var scope = _fx.Factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<PaymentService>().ReconcilePendingPaymentsAsync();
        }
        Assert.Equal(AppointmentStatus.CONFIRMED, await StatusAsync());
        Assert.Equal(PaymentStatus.SUCCESS, await WithDbAsync((db, _) => db.Payments.Where(p => p.Appointment!.Code == code).Select(p => p.Status).SingleAsync()));
    }

    [Fact]
    public async Task H18_HIS_bao_bac_si_nghi_phai_dung_khoa_API_moi_khoa_khung_gio()
    {
        var f = await NewSlotAsync();
        var day = await WithDbAsync((_, clock) => Task.FromResult(clock.ToVnTime(f.StartUtc).ToString("yyyy-MM-dd")));
        async Task<HttpStatusCode> SendAsync(string? key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/his/doctor-schedule-change")
            {
                Content = JsonContent.Create(new { doctorId = f.DoctorId, fromDate = day, toDate = day, autoCancelAndRefund = true, reason = "Nghỉ ốm" })
            };
            if (key is not null) request.Headers.Add("X-His-Api-Key", key);
            return (await _fx.Factory.CreateClient().SendAsync(request)).StatusCode;
        }
        Task<SlotStatus> SlotAsync() => WithDbAsync((db, _) => db.TimeSlots.Where(x => x.Id == f.SlotId).Select(x => x.Status).SingleAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(null));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync("sai-khoa"));
        Assert.Equal(SlotStatus.AVAILABLE, await SlotAsync());

        var key = _fx.Factory.Services.GetRequiredService<IConfiguration>()["His:ApiKey"];
        Assert.Equal(HttpStatusCode.OK, await SendAsync(key));
        Assert.Equal(SlotStatus.BLOCKED, await SlotAsync());
    }
}
