namespace HospitalBooking.Web.Infrastructure.Options;

public class OutboxOptions
{
    public const string SectionName = "Outbox";

    public int PollSeconds { get; set; } = 2;
    public int MaxAttempts { get; set; } = 5;
}
