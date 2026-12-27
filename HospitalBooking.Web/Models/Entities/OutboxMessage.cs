using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Entities;

public class OutboxMessage
{
    public long Id { get; set; }
    public Guid MessageId { get; set; }
    public OutboxType Type { get; set; }
    public int? AggregateId { get; set; }
    public string Payload { get; set; } = string.Empty;
    public OutboxStatus Status { get; set; } = OutboxStatus.PENDING;
    /// <summary>Thứ tự gửi: 0 là tin phát sinh từ thao tác của người dùng, 1 là tin gửi hàng loạt (nhắc lịch).</summary>
    public int Priority { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public string? LastError { get; set; }
}
