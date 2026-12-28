using System.Globalization;
using System.Text.Json;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

public class NotificationService
{
    /// <summary>Tin nhắc lịch gửi hàng loạt, xếp sau tin xác nhận, đổi, hủy lịch để những tin đó tới trong vài giây.</summary>
    private const int BulkPriority = 1;

    private readonly IOutbox _outbox;
    private readonly IClock _clock;

    public NotificationService(IOutbox outbox, IClock clock)
    {
        _outbox = outbox;
        _clock = clock;
    }

    public Task EnqueueConfirmationAsync(Appointment appt, string patientPhone, string patientName, DateTime startAtUtc, string doctorName, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "CONFIRMATION",
            $"Xac nhan lich kham {appt.Code}: {patientName}, BS {doctorName} luc {_clock.ToVnTime(startAtUtc):dd/MM/yyyy HH:mm}.", ct);

    public Task EnqueueCancellationAsync(Appointment appt, string patientPhone, string patientName, DateTime startAtUtc, bool hospitalCancelled, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "CANCELLATION",
            hospitalCancelled
                ? $"Thong bao: Lich kham {appt.Code} luc {_clock.ToVnTime(startAtUtc):dd/MM/yyyy HH:mm} da bi huy do thay doi lich bac si. Tien kham se duoc hoan 100%."
                : $"Lich kham {appt.Code} luc {_clock.ToVnTime(startAtUtc):dd/MM/yyyy HH:mm} cua {patientName} da duoc huy.", ct);

    public Task EnqueueRescheduleAsync(Appointment appt, string patientPhone, DateTime newStartAtUtc, string doctorName, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "RESCHEDULE",
            $"Lich kham {appt.Code} da duoc doi sang {_clock.ToVnTime(newStartAtUtc):dd/MM/yyyy HH:mm}, BS {doctorName}.", ct);

    /// <summary>Bác sĩ nghỉ hoặc ca bị hủy mà lịch chưa tự hủy: báo người bệnh biết trước khi nhân viên gọi điện.</summary>
    public Task EnqueueDoctorAbsenceAsync(Appointment appt, string patientPhone, DateTime startAtUtc, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "DOCTOR_ABSENCE",
            $"Thong bao: Bac si khong the kham lich {appt.Code} luc {_clock.ToVnTime(startAtUtc):dd/MM/yyyy HH:mm}. Benh vien se goi dien de ho tro doi lich, hoac huy va hoan 100%.", ct);

    /// <summary>Thanh toán đến muộn, khung giờ đã có người khác: lịch không được xác nhận và tiền sẽ được hoàn.</summary>
    public Task EnqueueLatePaymentAsync(Appointment appt, string patientPhone, decimal amount, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "LATE_PAYMENT",
            $"Lich kham {appt.Code} khong duoc xac nhan vi khung gio khong con trong khi nhan thanh toan. So tien {FormatVnd(amount)} se duoc hoan 100%.", ct);

    public Task EnqueueRefundAsync(Appointment appt, string patientPhone, decimal amount, int percent, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "REFUND",
            $"Benh vien da hoan {FormatVnd(amount)} ({percent}%) tien kham cua lich {appt.Code}.", ct);

    private static string FormatVnd(decimal amount)
        => amount.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '.') + " VND";

    public Task EnqueueReminderAsync(Appointment appt, string patientPhone, DateTime startAtUtc, string doctorName, CancellationToken ct = default)
        => EnqueueSmsAsync(appt.Id, patientPhone, "REMINDER",
            $"Nhac lich kham {appt.Code}: Quy khach co lich voi BS {doctorName} luc {_clock.ToVnTime(startAtUtc):dd/MM/yyyy HH:mm}.", ct, BulkPriority);

    private Task EnqueueSmsAsync(int appointmentId, string phone, string kind, string content, CancellationToken ct, int priority = 0)
    {
        var now = _clock.UtcNow;
        var payload = JsonSerializer.Serialize(new { Phone = phone, Kind = kind, Content = content });
        return _outbox.AddAsync(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = OutboxType.SMS,
            AggregateId = appointmentId,
            Payload = payload,
            Status = OutboxStatus.PENDING,
            Priority = priority,
            Attempts = 0,
            NextAttemptAt = now,
            CreatedAt = now
        }, ct);
    }
}
