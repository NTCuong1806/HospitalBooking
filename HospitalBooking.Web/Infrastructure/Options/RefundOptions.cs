namespace HospitalBooking.Web.Infrastructure.Options;

public class RefundOptions
{
    public const string SectionName = "Refund";

    public int FullRefundBeforeHours { get; set; } = 24;
    public int PartialRefundPercent { get; set; } = 50;
    public int MaxReschedules { get; set; } = 2;
}
