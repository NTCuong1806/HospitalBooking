namespace HospitalBooking.Web.Infrastructure.Options;

public class SmsOptions
{
    public const string SectionName = "Sms";

    /// <summary>"Log" (ghi vào log ứng dụng) hoặc "File" (ghi ra tệp riêng).</summary>
    public string Provider { get; set; } = "Log";
    public string FilePath { get; set; } = "logs/sms.txt";
}
