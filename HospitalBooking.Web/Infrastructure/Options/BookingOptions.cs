namespace HospitalBooking.Web.Infrastructure.Options;

public class BookingOptions
{
    public const string SectionName = "Booking";

    public int HoldMinutes { get; set; } = 10;
    public int CancelBeforeHours { get; set; } = 2;
    public int ReminderHoursBefore { get; set; } = 24;
    public int KioskIdleSeconds { get; set; } = 60;
    public int OnlineQuotaPercent { get; set; } = 70;
}
