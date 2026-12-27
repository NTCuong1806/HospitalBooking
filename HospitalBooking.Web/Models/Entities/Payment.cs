using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Entities;

public class Payment
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.PENDING;
    public string? ProviderTxnId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? RawCallback { get; set; }

    public Appointment? Appointment { get; set; }
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}
