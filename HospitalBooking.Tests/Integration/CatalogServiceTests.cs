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

/// <summary>Kiểm thử CatalogService: danh mục, lịch làm việc, sinh khung giờ, khóa khung, tra cứu công khai và bộ nhớ đệm.</summary>
public class CatalogServiceTests : DbTestBase
{
    public CatalogServiceTests(DbFixture fixture) : base(fixture) { }

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    private async Task<T> WithCatalogAsync<T>(Func<CatalogService, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<CatalogService>());
    }

    private async Task<(int SpecialtyId, int RoomId, int DoctorId)> NewCatalogAsync()
    {
        var t = Tag();
        return await WithDbAsync(async db =>
        {
            var spec = new Specialty { Name = "CT-" + t, ConsultationFee = 100000m, IsActive = true };
            var room = new Room { Code = "RC" + t, Name = "Phòng " + t, IsActive = true };
            db.Specialties.Add(spec);
            db.Rooms.Add(room);
            await db.SaveChangesAsync();
            var doc = new Doctor { SpecialtyId = spec.Id, FullName = "BS " + t, Title = "BS", IsActive = true };
            db.Doctors.Add(doc);
            await db.SaveChangesAsync();
            return (spec.Id, room.Id, doc.Id);
        });
    }

    // ---------- Chuyên khoa ----------

    [Fact]
    public async Task Tao_chuyen_khoa_thanh_cong_va_tu_choi_ten_trung()
    {
        var name = "Khoa-" + Tag();
        var ok = await WithCatalogAsync(c => c.CreateSpecialtyAsync("  " + name + "  ", "Mô tả", 150000m, true, "admin"));
        var dup = await WithCatalogAsync(c => c.CreateSpecialtyAsync(name, null, 1m, true, "admin"));

        Assert.True(ok.Succeeded, ok.ErrorMessage);
        Assert.Equal(name, ok.Data!.Name); // đã cắt khoảng trắng thừa
        Assert.False(dup.Succeeded);
        Assert.Contains("đã tồn tại", dup.ErrorMessage);
    }

    [Fact]
    public async Task Sua_chuyen_khoa_khong_ton_tai_va_doi_sang_ten_trung_bi_tu_choi()
    {
        var a = "A-" + Tag();
        var b = "B-" + Tag();
        var idA = (await WithCatalogAsync(c => c.CreateSpecialtyAsync(a, null, 1m, true, "admin"))).Data!.Id;
        await WithCatalogAsync(c => c.CreateSpecialtyAsync(b, null, 1m, true, "admin"));

        var notFound = await WithCatalogAsync(c => c.UpdateSpecialtyAsync(-1, "X", null, 1m, true, "admin"));
        var clash = await WithCatalogAsync(c => c.UpdateSpecialtyAsync(idA, b, null, 1m, true, "admin"));
        var ok = await WithCatalogAsync(c => c.UpdateSpecialtyAsync(idA, a + "-sua", "Mới", 999m, true, "admin"));

        Assert.False(notFound.Succeeded);
        Assert.False(clash.Succeeded);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
        var fresh = await WithCatalogAsync(c => c.GetSpecialtyByIdAsync(idA));
        Assert.Equal(999m, fresh!.ConsultationFee);
        Assert.Equal(a + "-sua", fresh.Name);
    }

    [Fact]
    public async Task Ngung_hoat_dong_hoac_xoa_chuyen_khoa_con_bac_si_bi_tu_choi()
    {
        var (specId, _, _) = await NewCatalogAsync(); // có một bác sĩ đang hoạt động

        var currentName = (await WithCatalogAsync(x => x.GetSpecialtyByIdAsync(specId)))!.Name;
        var deactivate = await WithCatalogAsync(c => c.UpdateSpecialtyAsync(specId, currentName, null, 100000m, false, "admin"));
        var softDelete = await WithCatalogAsync(c => c.SoftDeleteSpecialtyAsync(specId, "admin"));

        Assert.False(deactivate.Succeeded);
        Assert.False(softDelete.Succeeded);
        Assert.Contains("bác sĩ", softDelete.ErrorMessage ?? "");
        Assert.False((await WithCatalogAsync(c => c.SoftDeleteSpecialtyAsync(-5, "admin"))).Succeeded);
    }

    [Fact]
    public async Task Xoa_mem_chuyen_khoa_khong_con_bac_si_thi_thanh_cong()
    {
        var id = (await WithCatalogAsync(c => c.CreateSpecialtyAsync("Mem-" + Tag(), null, 1m, true, "admin"))).Data!.Id;

        var r = await WithCatalogAsync(c => c.SoftDeleteSpecialtyAsync(id, "admin"));

        Assert.True(r.Succeeded, r.ErrorMessage);
        Assert.False((await WithCatalogAsync(c => c.GetSpecialtyByIdAsync(id)))!.IsActive);
    }

    // ---------- Phòng khám ----------

    [Fact]
    public async Task Phong_kham_tao_sua_va_xoa_mem()
    {
        var code = "P" + Tag();
        var created = await WithCatalogAsync(c => c.CreateRoomAsync(code, "Phòng " + code, "Tầng 2", true, "admin"));
        Assert.True(created.Succeeded, created.ErrorMessage);
        var id = created.Data!.Id;

        var updated = await WithCatalogAsync(c => c.UpdateRoomAsync(id, code, "Đổi tên", "Tầng 3", true, "admin"));
        var missing = await WithCatalogAsync(c => c.UpdateRoomAsync(-1, code, "x", null, true, "admin"));
        var deleted = await WithCatalogAsync(c => c.SoftDeleteRoomAsync(id, "admin"));

        Assert.True(updated.Succeeded, updated.ErrorMessage);
        Assert.False(missing.Succeeded);
        Assert.True(deleted.Succeeded, deleted.ErrorMessage);
        Assert.False((await WithCatalogAsync(c => c.GetRoomByIdAsync(id)))!.IsActive);
    }

    // ---------- Bác sĩ ----------

    [Fact]
    public async Task Bac_si_ma_HIS_trung_bi_tu_choi_va_sua_thanh_cong()
    {
        var (specId, _, doctorId) = await NewCatalogAsync();
        var his = "HIS" + Tag();
        var first = await WithCatalogAsync(c => c.CreateDoctorAsync(specId, "BS Một", "BS", "0900000001", "a@t.local", his, true, null, "admin"));
        var dup = await WithCatalogAsync(c => c.CreateDoctorAsync(specId, "BS Hai", "BS", null, null, his.ToLowerInvariant(), true, null, "admin"));

        Assert.True(first.Succeeded, first.ErrorMessage);
        Assert.False(dup.Succeeded);
        Assert.Contains("Mã HIS", dup.ErrorMessage);

        var upd = await WithCatalogAsync(c => c.UpdateDoctorAsync(doctorId, specId, "BS Đã sửa", "ThS.BS", "0900000002", "x@t.local", null, true, null, "admin"));
        var missing = await WithCatalogAsync(c => c.UpdateDoctorAsync(-1, specId, "x", null, null, null, null, true, null, "admin"));
        Assert.True(upd.Succeeded, upd.ErrorMessage);
        Assert.False(missing.Succeeded);
        Assert.Equal("BS Đã sửa", (await WithCatalogAsync(c => c.GetDoctorByIdAsync(doctorId)))!.FullName);
    }

    [Fact]
    public async Task Xoa_mem_bac_si_va_tra_cuu_cong_khai()
    {
        var (specId, _, doctorId) = await NewCatalogAsync();

        var deleted = await WithCatalogAsync(c => c.SoftDeleteDoctorAsync(doctorId, "admin"));
        var missing = await WithCatalogAsync(c => c.SoftDeleteDoctorAsync(-1, "admin"));

        Assert.True(deleted.Succeeded, deleted.ErrorMessage);
        Assert.False(missing.Succeeded);
        Assert.False((await WithCatalogAsync(c => c.GetDoctorByIdAsync(doctorId)))!.IsActive);
        var active = await WithCatalogAsync(c => c.GetActiveDoctorsAsync(specId));
        Assert.DoesNotContain(active, d => d.Id == doctorId);
    }

    [Fact]
    public async Task Tra_cuu_cong_khai_dem_so_cho_trong_va_ngay_co_lich()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithDbAsync(async db =>
        {
            // Khung đã đặt không được tính là chỗ trống
            var slot = await db.TimeSlots.FirstAsync(s => s.Id == f.SlotId);
            slot.Status = SlotStatus.BOOKED;
            await db.SaveChangesAsync();
        });
        var extra = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(50)));
        _ = extra;

        var doctors = await WithCatalogAsync(c => c.GetPublicDoctorsAsync(f.SpecialtyId, null));
        var (doc, available) = doctors.Single(d => d.Doctor.Id == f.DoctorId);
        var dates = await WithCatalogAsync(c => c.GetDoctorScheduledDatesNext14DaysAsync(f.DoctorId));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc));
        var slotsOfDay = await WithCatalogAsync(c => c.GetDoctorSlotsForDateAsync(f.DoctorId, day));

        Assert.Equal(f.DoctorId, doc.Id);
        Assert.Equal(1, available);
        Assert.Contains(day, dates);
        Assert.True(slotsOfDay.Count >= 2);
        _ = (await WithCatalogAsync(c => c.GetPublicSpecialtiesAsync(null)));
    }

    // ---------- Lịch làm việc và khung giờ ----------

    [Fact]
    public async Task Sua_ca_lam_viec_kiem_tra_hop_le_va_xung_dot()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(5);
        var other = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(8, 0), new TimeOnly(9, 0), 20, false, "admin"));
        var mine = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(14, 0), new TimeOnly(15, 0), 20, false, "admin"));
        var id = mine.Data!.Id;

        var missing = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(-1, f.DoctorId, f.RoomId, day, new TimeOnly(8, 0), new TimeOnly(9, 0), 20, "admin"));
        var badRange = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, f.RoomId, day, new TimeOnly(10, 0), new TimeOnly(9, 0), 20, "admin"));
        var badSlot = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, f.RoomId, day, new TimeOnly(10, 0), new TimeOnly(11, 0), 5, "admin"));
        var clash = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, f.RoomId, day, new TimeOnly(8, 30), new TimeOnly(9, 30), 20, "admin"));
        var ok = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(id, f.DoctorId, f.RoomId, day, new TimeOnly(10, 0), new TimeOnly(11, 0), 20, "admin"));

        Assert.False(missing.Succeeded);
        Assert.False(badRange.Succeeded);
        Assert.False(badSlot.Succeeded);
        Assert.False(clash.Succeeded);
        Assert.True(other.Succeeded);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
        var s = await WithCatalogAsync(c => c.GetWorkScheduleByIdAsync(id));
        Assert.Equal(new TimeOnly(10, 0), s!.StartTime);
    }

    [Fact]
    public async Task Huy_ca_lam_viec_khoa_khung_va_huy_lai_bi_tu_choi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(6);
        var created = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(15, 0), new TimeOnly(16, 0), 20, true, "admin"));
        var id = created.Data!.Id;

        var cancel = await WithCatalogAsync(c => c.CancelWorkScheduleAsync(id, "admin"));
        var again = await WithCatalogAsync(c => c.CancelWorkScheduleAsync(id, "admin"));
        var missing = await WithCatalogAsync(c => c.CancelWorkScheduleAsync(-1, "admin"));

        Assert.True(cancel.Succeeded, cancel.ErrorMessage);
        Assert.False(again.Succeeded);
        Assert.False(missing.Succeeded);
        var slots = await WithCatalogAsync(c => c.GetSlotsByScheduleIdAsync(id));
        Assert.NotEmpty(slots);
        Assert.All(slots, sl => Assert.Equal(SlotStatus.BLOCKED, sl.Status));
    }

    [Fact]
    public async Task Sinh_khung_theo_khoang_ngay_kiem_tra_tu_ngay_va_ket_qua()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(7);
        var created = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(17, 0), new TimeOnly(18, 0), 20, false, "admin"));
        var id = created.Data!.Id;

        var reversed = await WithCatalogAsync(c => c.GenerateSlotsForRangeAsync(day.AddDays(1), day, "admin"));
        var range = await WithCatalogAsync(c => c.GenerateSlotsForRangeAsync(day, day, "admin"));
        var single = await WithCatalogAsync(c => c.GenerateSlotsForScheduleAsync(id, "admin"));
        var missing = await WithCatalogAsync(c => c.GenerateSlotsForScheduleAsync(-1, "admin"));

        Assert.False(reversed.Succeeded);
        Assert.True(range.Succeeded, range.ErrorMessage);
        Assert.Equal((0, 3), single.Data);     // đã sinh từ khoảng ngày nên lần này bỏ qua hết
        Assert.False(missing.Succeeded);
    }

    [Fact]
    public async Task Chan_va_mo_khung_gio()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var booked = await WithDbAsync(db => TestData.AddSlotAsync(db, Clock, f, TimeSpan.FromHours(50)));
        await WithDbAsync(async db =>
        {
            (await db.TimeSlots.FirstAsync(s => s.Id == booked)).Status = SlotStatus.BOOKED;
            await db.SaveChangesAsync();
        });

        var block = await WithCatalogAsync(c => c.ToggleSlotBlockAsync(f.SlotId, true, "admin"));
        var blockBooked = await WithCatalogAsync(c => c.ToggleSlotBlockAsync(booked, true, "admin"));
        var unblock = await WithCatalogAsync(c => c.ToggleSlotBlockAsync(f.SlotId, false, "admin"));
        var unblockAgain = await WithCatalogAsync(c => c.ToggleSlotBlockAsync(f.SlotId, false, "admin"));
        var missing = await WithCatalogAsync(c => c.ToggleSlotBlockAsync(-1, true, "admin"));

        Assert.True(block.Succeeded);
        Assert.False(blockBooked.Succeeded);
        Assert.True(unblock.Succeeded);
        Assert.False(unblockAgain.Succeeded);
        Assert.False(missing.Succeeded);
    }

    [Fact]
    public async Task Bo_nho_dem_duoc_xoa_khi_tao_chuyen_khoa_moi()
    {
        var before = await WithCatalogAsync(c => c.GetActiveSpecialtiesAsync());
        var name = "Moi-" + Tag();
        await WithCatalogAsync(c => c.CreateSpecialtyAsync(name, null, 1m, true, "admin"));
        var after = await WithCatalogAsync(c => c.GetActiveSpecialtiesAsync());

        Assert.DoesNotContain(before, s => s.Name == name);
        Assert.Contains(after, s => s.Name == name);
    }

    [Fact]
    public async Task Xung_dot_lich_bao_ro_phong_hoac_bac_si_va_kiem_tra_thoi_luong_ca()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        var day = DateOnly.FromDateTime(((IClock)Clock).ToVnTime(f.StartUtc)).AddDays(20);
        var (doc2, room2) = await WithCatalogAsync(async c =>
        {
            var d = await c.CreateDoctorAsync(f.SpecialtyId, "BS X" + Guid.NewGuid().ToString("N")[..4], "BS", null, null, null, true, null, "admin");
            var r = await c.CreateRoomAsync("RX" + Guid.NewGuid().ToString("N")[..6], "Phòng X", null, true, "admin");
            return (d.Data!.Id, r.Data!.Id);
        });
        var a = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day, new TimeOnly(8, 0), new TimeOnly(9, 0), 20, false, "admin"));
        Assert.True(a.Succeeded, a.ErrorMessage);

        var roomClash = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(doc2, f.RoomId, day, new TimeOnly(8, 30), new TimeOnly(9, 30), 20, false, "admin"));
        var doctorClash = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, room2, day, new TimeOnly(8, 30), new TimeOnly(9, 30), 20, false, "admin"));
        var other = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(doc2, room2, day, new TimeOnly(14, 0), new TimeOnly(15, 0), 20, false, "admin"));
        var updRoom = await WithCatalogAsync(c => c.UpdateWorkScheduleAsync(other.Data!.Id, doc2, f.RoomId, day, new TimeOnly(8, 30), new TimeOnly(9, 30), 20, "admin"));
        var tooShort = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day.AddDays(1), new TimeOnly(8, 0), new TimeOnly(9, 0), 5, false, "admin"));
        var tooLong = await WithCatalogAsync(c => c.CreateWorkScheduleAsync(f.DoctorId, f.RoomId, day.AddDays(1), new TimeOnly(8, 0), new TimeOnly(9, 0), 70, false, "admin"));

        Assert.False(roomClash.Succeeded);
        Assert.Contains("Phòng", roomClash.ErrorMessage);
        Assert.False(doctorClash.Succeeded);
        Assert.Contains("Bác sĩ", doctorClash.ErrorMessage);
        Assert.False(updRoom.Succeeded);
        Assert.Contains("Phòng", updRoom.ErrorMessage);
        Assert.False(tooShort.Succeeded);
        Assert.False(tooLong.Succeeded);
    }

    [Fact]
    public async Task Ngung_hoat_dong_bac_si_va_phong_con_lich_tuong_lai_bi_tu_choi()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithDbAsync(db => TestData.CreateConfirmedAsync(db, Clock, f)); // bác sĩ có lịch hẹn tương lai

        var doctorBlocked = await WithCatalogAsync(c => c.UpdateDoctorAsync(f.DoctorId, f.SpecialtyId, "BS đổi", "BS", null, null, null, false, null, "admin"));
        var roomBlocked = await WithCatalogAsync(c => c.UpdateRoomAsync(f.RoomId, "RC-" + f.RoomId, "Phòng", null, false, "admin"));

        Assert.False(doctorBlocked.Succeeded);
        Assert.False(roomBlocked.Succeeded);
    }

    [Fact]
    public async Task Ma_HIS_bac_si_khi_cap_nhat_chi_trung_voi_bac_si_khac()
    {
        var code = "HX" + Guid.NewGuid().ToString("N")[..6];
        var specId = (await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)))).SpecialtyId;
        var first = await WithCatalogAsync(c => c.CreateDoctorAsync(specId, "BS A", "BS", null, null, code, true, null, "admin"));
        var second = await WithCatalogAsync(c => c.CreateDoctorAsync(specId, "BS B", "BS", null, null, null, true, null, "admin"));

        var dup = await WithCatalogAsync(c => c.UpdateDoctorAsync(second.Data!.Id, specId, "BS B", "BS", null, null, code, true, null, "admin"));
        var same = await WithCatalogAsync(c => c.UpdateDoctorAsync(first.Data!.Id, specId, "BS A", "BS", null, null, code, true, null, "admin"));

        Assert.False(dup.Succeeded);
        Assert.True(same.Succeeded, same.ErrorMessage);
    }

    [Fact]
    public async Task Bo_nho_dem_tra_lai_cung_doi_tuong_khi_con_hieu_luc()
    {
        var first = await WithCatalogAsync(c => c.GetPublicSpecialtiesAsync(null));
        var second = await WithCatalogAsync(c => c.GetPublicSpecialtiesAsync(null));
        Assert.Same(first, second);
    }
}
