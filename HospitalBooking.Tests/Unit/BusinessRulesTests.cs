using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>U08–U12: trùng lịch người bệnh, chồng ca làm việc, sinh khung giờ, chữ ký HMAC và thống kê.</summary>
public class BusinessRulesTests : DbTestBase
{
    public BusinessRulesTests(DbFixture fixture) : base(fixture) { }

    [Fact]
    public async Task U08_Nguoi_benh_co_hai_lich_trung_thoi_gian_bi_tu_choi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var overlapping = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(48) + TimeSpan.FromMinutes(10)));
        var adjacent = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(48) + TimeSpan.FromMinutes(20)));

        var first = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>()
            .StartHoldAsync(f.SlotId, "u-u08", f.PatientId, Channel.WEB));
        Assert.True(first.Succeeded, first.ErrorMessage);

        var second = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>()
            .StartHoldAsync(overlapping, "u-u08", f.PatientId, Channel.WEB));
        var third = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>()
            .StartHoldAsync(adjacent, "u-u08", f.PatientId, Channel.WEB));

        Assert.False(second.Succeeded);
        Assert.Contains("trùng", second.ErrorMessage ?? "");
        Assert.True(third.Succeeded, third.ErrorMessage); // liền kề, không chồng: được phép
    }

    [Fact]
    public async Task U09_Ca_lam_viec_chong_ca_bi_tu_choi_con_ca_lien_ke_thi_duoc_tao()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));
        await using var scope = Host.Scope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();

        // Ca gốc của bộ dữ liệu là 09:00–10:00 cùng bác sĩ và phòng
        var overlap = await catalog.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(9, 30), new TimeOnly(10, 30), 20, false, "admin");
        var adjacent = await catalog.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(10, 0), new TimeOnly(11, 0), 20, false, "admin");

        Assert.False(overlap.Succeeded);
        Assert.Contains("Xung đột", overlap.ErrorMessage ?? "");
        Assert.True(adjacent.Succeeded, adjacent.ErrorMessage);
    }

    [Fact]
    public async Task U10_Sinh_khung_gio_dung_so_luong_va_gio_va_khong_trung_khi_sinh_lai()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(3);
        await using var scope = Host.Scope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();

        // Ca 13:00–14:00, khung 20 phút -> 3 khung: 13:00, 13:20, 13:40
        var created = await catalog.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(13, 0), new TimeOnly(14, 0), 20, true, "admin");
        Assert.True(created.Succeeded, created.ErrorMessage);
        var scheduleId = created.Data!.Id;

        await WithDbAsync(async db =>
        {
            var starts = await db.TimeSlots.AsNoTracking().Where(s => s.WorkScheduleId == scheduleId).OrderBy(s => s.StartAt).Select(s => s.StartAt).ToListAsync();
            Assert.Equal(3, starts.Count);
            var vn = starts.Select(s => ((IClock)Clock).ToVnTime(s).TimeOfDay).ToList();
            Assert.Equal(new[] { new TimeSpan(13, 0, 0), new TimeSpan(13, 20, 0), new TimeSpan(13, 40, 0) }, vn);
        });

        var again = await catalog.GenerateSlotsForScheduleAsync(scheduleId, "admin");
        Assert.True(again.Succeeded, again.ErrorMessage);
        Assert.Equal((0, 3), again.Data);
        await WithDbAsync(async db =>
            Assert.Equal(3, await db.TimeSlots.CountAsync(s => s.WorkScheduleId == scheduleId)));
    }

    [Fact]
    public async Task U11_Chu_ky_HMAC_dung_duoc_chap_nhan_sai_hoac_thieu_bi_tu_choi()
    {
        await using var scope = Host.Scope();
        var gateway = scope.ServiceProvider.GetRequiredService<IPaymentGateway>();
        const string body = "{\"OrderCode\":\"ORD-1\",\"Amount\":200000,\"Status\":\"SUCCESS\"}";
        var sig = gateway.ComputeSignature(body);

        Assert.True(gateway.VerifySignature(body, sig));
        Assert.False(gateway.VerifySignature(body.Replace("200000", "1"), sig));   // nội dung bị sửa
        Assert.False(gateway.VerifySignature(body, sig[..^2] + "00"));            // chữ ký sai
        Assert.False(gateway.VerifySignature(body, null));                         // thiếu chữ ký
        Assert.False(gateway.VerifySignature(body, ""));
    }

    [Fact]
    public async Task U12_Thong_ke_tinh_dung_tren_du_lieu_mau()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48), SlotQuota.ONLINE, 200000m));
        var second = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(49)));
        await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f, 200000m));
        await WithDbAsync(db => TestData.CreateConfirmedOnSlotAsync(db, Clock, second, f.OtherPatientId, "pb"));

        // Chuyên khoa, trạng thái và tỷ lệ lấp đầy lọc theo ngày khám (khung giờ); tổng quan lọc theo ngày tạo lịch.
        var slotDay = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));
        var createdDay = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(Clock.UtcNow));
        await using var scope = Host.Scope();
        var reports = scope.ServiceProvider.GetRequiredService<ReportService>();

        var bySlotDay = await reports.GetDashboardAsync(slotDay, slotDay);
        var byCreatedDay = await reports.GetDashboardAsync(createdDay, createdDay);

        var specName = await WithDbAsync(async db => (await db.Specialties.AsNoTracking().FirstAsync(s => s.Id == f.SpecialtyId)).Name);
        Assert.Equal(2, bySlotDay.BySpecialty.Single(x => x.SpecialtyName == specName).Count);
        Assert.True(bySlotDay.ByStatus.Single(x => x.Status == "CONFIRMED").Count >= 2);
        var fill = bySlotDay.FillRates.Single(x => x.SpecialtyName == specName);
        Assert.Equal((2, 2), (fill.TotalSlots, fill.BookedSlots));
        Assert.True(byCreatedDay.Summary.ConfirmedAppointments >= 2);
        Assert.True(byCreatedDay.Summary.TotalAppointments >= byCreatedDay.Summary.ConfirmedAppointments);
    }
}
