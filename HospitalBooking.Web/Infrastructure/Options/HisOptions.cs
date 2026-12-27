namespace HospitalBooking.Web.Infrastructure.Options;

public class HisOptions
{
    public const string SectionName = "His";

    public string Provider { get; set; } = "Simulator";
    public string SimulatorFailureMode { get; set; } = "None";
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
}
