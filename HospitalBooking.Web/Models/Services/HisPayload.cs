using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

/// <summary>
/// Dựng nội dung tin đồng bộ gửi HIS. Mọi thay đổi của lịch hẹn (xác nhận, đổi, hủy) dùng chung một cấu trúc:
/// lịch hẹn, bác sĩ, phòng, giờ khám và người bệnh kèm mã hồ sơ HIS nếu đã liên kết.
/// Không gửi CCCD và số thẻ BHYT.
/// </summary>
public static class HisPayload
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Confirmed(Appointment appt, string orderCode, IClock clock)
        => Build("CONFIRM", appt, appt.TimeSlot!, clock, orderCode: orderCode);

    public static string Rescheduled(Appointment appt, TimeSlot newSlot, IClock clock)
        => Build("RESCHEDULE", appt, newSlot, clock);

    public static string Cancelled(Appointment appt, CancelSource source, string? reason, IClock clock)
        => Build("CANCEL", appt, appt.TimeSlot!, clock, source: source, reason: reason);

    private static string Build(string action, Appointment appt, TimeSlot slot, IClock clock,
        string? orderCode = null, CancelSource? source = null, string? reason = null)
        => JsonSerializer.Serialize(new
        {
            Action = action,
            appt.Code,
            Channel = appt.Channel.ToString(),
            StartAt = VnTime(slot.StartAt, clock),
            EndAt = VnTime(slot.EndAt, clock),
            Doctor = new
            {
                slot.Doctor?.HisDoctorCode,
                slot.Doctor?.FullName,
                Specialty = slot.Doctor?.Specialty?.Name
            },
            Room = slot.Room?.Code,
            Patient = new
            {
                appt.Patient?.HisPatientCode,
                appt.Patient?.FullName,
                DateOfBirth = appt.Patient?.DateOfBirth.ToString("yyyy-MM-dd"),
                Gender = appt.Patient?.Gender.ToString(),
                appt.Patient?.Phone
            },
            OrderCode = orderCode,
            CancelSource = source?.ToString(),
            CancelReason = reason
        }, Json);

    private static string VnTime(DateTime utc, IClock clock) => clock.ToVnTime(utc).ToString("yyyy-MM-dd'T'HH:mm:ss") + "+07:00";
}
