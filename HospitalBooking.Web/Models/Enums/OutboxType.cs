namespace HospitalBooking.Web.Models.Enums;

public enum OutboxType
{
    HIS_APPOINTMENT,
    HIS_CANCEL,
    PAYMENT_REFUND,
    SMS,
    EMAIL
}
