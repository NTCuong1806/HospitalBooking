using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Entities;

public class TimeSlot
{
    public int Id { get; set; }
    public int WorkScheduleId { get; set; }
    public int DoctorId { get; set; }
    public int RoomId { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public SlotStatus Status { get; set; } = SlotStatus.AVAILABLE;
    public SlotQuota Quota { get; set; } = SlotQuota.ONLINE;
    public string? HeldByUserId { get; set; }
    public DateTime? HeldUntil { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public WorkSchedule? WorkSchedule { get; set; }
    public Doctor? Doctor { get; set; }
    public Room? Room { get; set; }
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
