using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>Thông tin một bộ dữ liệu test: chuyên khoa, bác sĩ, phòng, khung giờ và hai người bệnh.</summary>
public sealed record SlotFixture(int SpecialtyId, int DoctorId, int RoomId, int ScheduleId, int SlotId, int PatientId, int OtherPatientId, DateTime StartUtc);

/// <summary>Tạo dữ liệu mới cho từng kiểm thử để không phụ thuộc thứ tự chạy.</summary>
public static class TestData
{
    public static async Task<SlotFixture> CreateAsync(BookingDbContext db, IClock clock, TimeSpan offset,
        SlotQuota quota = SlotQuota.ONLINE, decimal fee = 200000m)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var startUtc = TruncateToMinute(clock.UtcNow.Add(offset));
        var startVn = clock.ToVnTime(startUtc);

        var spec = new Specialty { Name = "CK-" + tag, Description = "Test", ConsultationFee = fee, IsActive = true };
        var room = new Room { Code = "R" + tag, Name = "Phòng " + tag, Location = "Test", IsActive = true };
        db.Specialties.Add(spec);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();

        var doctor = new Doctor { SpecialtyId = spec.Id, FullName = "BS " + tag, Title = "BS", Phone = "0900" + tag[..4], Email = tag + "@t.local", IsActive = true };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();

        var ws = new WorkSchedule
        {
            DoctorId = doctor.Id, RoomId = room.Id, WorkDate = DateOnly.FromDateTime(startVn),
            StartTime = TimeOnly.FromDateTime(startVn), EndTime = TimeOnly.FromDateTime(startVn.AddMinutes(60)),
            SlotMinutes = 20, Status = WorkScheduleStatus.ACTIVE
        };
        db.WorkSchedules.Add(ws);
        await db.SaveChangesAsync();

        var slot = new TimeSlot
        {
            WorkScheduleId = ws.Id, DoctorId = doctor.Id, RoomId = room.Id,
            StartAt = startUtc, EndAt = startUtc.AddMinutes(20), Status = SlotStatus.AVAILABLE, Quota = quota
        };
        db.TimeSlots.Add(slot);
        await db.SaveChangesAsync();

        var p1 = NewPatient(tag + "a");
        var p2 = NewPatient(tag + "b");
        db.Patients.AddRange(p1, p2);
        await db.SaveChangesAsync();

        return new SlotFixture(spec.Id, doctor.Id, room.Id, ws.Id, slot.Id, p1.Id, p2.Id, startUtc);
    }

    /// <summary>Thêm một khung giờ mới cho cùng bác sĩ và phòng của bộ dữ liệu.</summary>
    public static async Task<int> AddSlotAsync(BookingDbContext db, IClock clock, SlotFixture f, TimeSpan offset, SlotQuota quota = SlotQuota.ONLINE)
    {
        var start = TruncateToMinute(clock.UtcNow.Add(offset));
        var slot = new TimeSlot
        {
            WorkScheduleId = f.ScheduleId, DoctorId = f.DoctorId, RoomId = f.RoomId,
            StartAt = start, EndAt = start.AddMinutes(20), Status = SlotStatus.AVAILABLE, Quota = quota
        };
        db.TimeSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot.Id;
    }

    public static async Task<int[]> CreatePatientsAsync(BookingDbContext db, int count)
    {
        var list = Enumerable.Range(0, count).Select(i => NewPatient("many" + Guid.NewGuid().ToString("N")[..6] + i)).ToList();
        db.Patients.AddRange(list);
        await db.SaveChangesAsync();
        return list.Select(p => p.Id).ToArray();
    }

    /// <summary>Tạo lịch CONFIRMED đã thanh toán thành công, khung giờ BOOKED.</summary>
    public static async Task<(int ApptId, string Code, int PaymentId)> CreateConfirmedAsync(BookingDbContext db, IClock clock, SlotFixture f, decimal amount = 200000m)
    {
        var slot = await db.TimeSlots.FindAsync(f.SlotId) ?? throw new InvalidOperationException("slot");
        slot.Status = SlotStatus.BOOKED;
        var code = "LT" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var appt = new Appointment
        {
            Code = code, PatientId = f.PatientId, TimeSlotId = f.SlotId, Status = AppointmentStatus.CONFIRMED,
            Channel = Channel.WEB, CreatedAt = clock.UtcNow, CreatedByUserId = "patient-user", ConfirmedAt = clock.UtcNow
        };
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();
        var pay = new Payment
        {
            AppointmentId = appt.Id, OrderCode = "ORD" + code, Amount = amount, Status = PaymentStatus.SUCCESS,
            ProviderTxnId = "TXN" + code, CreatedAt = clock.UtcNow, PaidAt = clock.UtcNow
        };
        db.Payments.Add(pay);
        await db.SaveChangesAsync();
        return (appt.Id, code, pay.Id);
    }

    /// <summary>Tạo lịch CONFIRMED trên một khung và người bệnh cụ thể (khung chuyển sang BOOKED).</summary>
    public static async Task<(int ApptId, string Code)> CreateConfirmedOnSlotAsync(BookingDbContext db, IClock clock, int slotId, int patientId, string createdBy)
    {
        var slot = await db.TimeSlots.FindAsync(slotId) ?? throw new InvalidOperationException("slot");
        slot.Status = SlotStatus.BOOKED;
        var code = "LC" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var appt = new Appointment
        {
            Code = code, PatientId = patientId, TimeSlotId = slotId, Status = AppointmentStatus.CONFIRMED,
            Channel = Channel.WEB, CreatedAt = clock.UtcNow, CreatedByUserId = createdBy, ConfirmedAt = clock.UtcNow
        };
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();
        return (appt.Id, code);
    }

    public static DateTime TruncateToMinute(DateTime utc) => new(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);

    private static Patient NewPatient(string tag) => new()
    {
        FullName = "NB " + tag, DateOfBirth = new DateOnly(1990, 1, 1), Gender = (Gender)0,
        Phone = "09" + Math.Abs(tag.GetHashCode()).ToString("D8")[..8]
    };
}
