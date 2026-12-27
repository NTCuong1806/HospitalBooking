using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Entities;

public class Appointment
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int PatientId { get; set; }
    public int TimeSlotId { get; set; }
    public AppointmentStatus Status { get; set; }
    public Channel Channel { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedByUserId { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public int? RescheduledFromId { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public int RescheduleCount { get; set; }
    public CancelSource? CancelSource { get; set; }
    public DateTime? HoldExpiresAt { get; set; }

    /// <summary>Thời điểm lịch hẹn bị đánh dấu do bác sĩ nghỉ đột xuất (null nếu không bị ảnh hưởng). Nhân viên cần liên hệ hoặc hủy kèm hoàn tiền.</summary>
    public DateTime? DoctorAbsenceFlaggedAt { get; set; }

    public Patient? Patient { get; set; }
    public TimeSlot? TimeSlot { get; set; }
    public Appointment? RescheduledFrom { get; set; }
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}
