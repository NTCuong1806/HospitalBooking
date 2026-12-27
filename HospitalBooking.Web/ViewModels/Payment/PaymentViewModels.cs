using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.ViewModels.Payment;

public class MockGatewayVM
{
    public string GatewayName { get; set; } = string.Empty;
    public string OrderCode { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string ReturnUrl { get; set; } = string.Empty;
    public string FailureMode { get; set; } = "None";
}

public class PaymentResultVM
{
    public string OrderCode { get; set; } = string.Empty;
    public string AppointmentCode { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public AppointmentStatus AppointmentStatus { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
    public int DoctorId { get; set; }
}

public class PaymentHistoryVM
{
    public IReadOnlyList<(string OrderCode, string AppointmentCode, decimal Amount, PaymentStatus Status, DateTime CreatedVn)> Payments { get; set; }
        = Array.Empty<(string, string, decimal, PaymentStatus, DateTime)>();
    public IReadOnlyList<(int Id, string AppointmentCode, decimal Amount, int Percent, RefundReason Reason, RefundStatus Status, DateTime CreatedVn)> Refunds { get; set; }
        = Array.Empty<(int, string, decimal, int, RefundReason, RefundStatus, DateTime)>();
}

public class RefundItemVM
{
    public int Id { get; set; }
    public string AppointmentCode { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public int Percent { get; set; }
    public RefundReason Reason { get; set; }
    public RefundStatus Status { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedVn { get; set; }
}

public class RefundIndexVM
{
    public RefundStatus? Status { get; set; }
    public RefundReason? Reason { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public PagedResult<RefundItemVM> Paged { get; set; } = new();
}
