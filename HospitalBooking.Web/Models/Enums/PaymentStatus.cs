namespace HospitalBooking.Web.Models.Enums;

public enum PaymentStatus
{
    PENDING,
    SUCCESS,
    FAILED,
    TIMEOUT,
    REFUND_REQUIRED,
    PARTIALLY_REFUNDED,
    REFUNDED
}
