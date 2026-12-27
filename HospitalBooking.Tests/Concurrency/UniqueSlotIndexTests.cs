using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Concurrency;

/// <summary>C04: chỉ mục duy nhất có điều kiện trên Appointments(TimeSlotId) là chốt cuối cùng chống đặt trùng.</summary>
public class UniqueSlotIndexTests : DbTestBase
{
    public UniqueSlotIndexTests(DbFixture fixture) : base(fixture) { }

    private static Appointment NewAppt(int patientId, int slotId, AppointmentStatus status, DateTime now) => new()
    {
        Code = "LU" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(),
        PatientId = patientId,
        TimeSlotId = slotId,
        Status = status,
        Channel = Channel.WEB,
        CreatedAt = now,
        CreatedByUserId = "c04"
    };

    [Fact]
    public async Task C04_Chen_hai_lich_hieu_luc_cung_khung_CSDL_tu_choi_lich_thu_hai()
    {
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithDbAsync(db =>
        {
            db.Appointments.Add(NewAppt(f.PatientId, f.SlotId, AppointmentStatus.CONFIRMED, Clock.UtcNow));
            return db.SaveChangesAsync();
        });

        // Chèn trực tiếp, bỏ qua tầng nghiệp vụ: CSDL phải từ chối
        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(db =>
        {
            db.Appointments.Add(NewAppt(f.OtherPatientId, f.SlotId, AppointmentStatus.SLOT_HELD, Clock.UtcNow));
            return db.SaveChangesAsync();
        }));

        // Lịch đã hủy không nằm trong chỉ mục có điều kiện nên được phép trên cùng khung
        await WithDbAsync(db =>
        {
            db.Appointments.Add(NewAppt(f.OtherPatientId, f.SlotId, AppointmentStatus.CANCELLED, Clock.UtcNow));
            return db.SaveChangesAsync();
        });

        await WithDbAsync(async db =>
            Assert.Equal(1, await db.Appointments.CountAsync(a => a.TimeSlotId == f.SlotId &&
                (a.Status == AppointmentStatus.CONFIRMED || a.Status == AppointmentStatus.SLOT_HELD))));
    }

    [Fact]
    public async Task C04b_Ung_dung_bao_het_cho_khi_CSDL_tu_choi_trong_luc_giu_cho()
    {
        // Tình huống bất thường: khung đã có lịch hiệu lực nhưng trạng thái khung bị đặt lại AVAILABLE.
        // Bước giữ chỗ vượt được kiểm tra trạng thái, còn chỉ mục duy nhất chặn lịch thứ hai.
        var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));
        await WithDbAsync(async db =>
        {
            db.Appointments.Add(NewAppt(f.PatientId, f.SlotId, AppointmentStatus.CONFIRMED, Clock.UtcNow));
            (await db.TimeSlots.FirstAsync(s => s.Id == f.SlotId)).Status = SlotStatus.AVAILABLE;
            await db.SaveChangesAsync();
        });

        var result = await WithScopeAsync(sp => sp.GetRequiredService<BookingService>()
            .StartHoldAsync(f.SlotId, "u-c04", f.OtherPatientId, Channel.WEB));

        Assert.False(result.Succeeded);
        Assert.Contains("vừa có người khác giữ", result.ErrorMessage ?? "");
        await WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.Appointments.CountAsync(a => a.TimeSlotId == f.SlotId &&
                (a.Status == AppointmentStatus.CONFIRMED || a.Status == AppointmentStatus.SLOT_HELD)));
            Assert.Equal(0, await db.Appointments.CountAsync(a => a.PatientId == f.OtherPatientId && a.TimeSlotId == f.SlotId));
        });
    }
}
