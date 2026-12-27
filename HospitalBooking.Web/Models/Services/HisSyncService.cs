using System.Text.Json;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

public class HisSyncService
{
    private readonly ISlotRepository _slots;
    private readonly IAppointmentRepository _appointments;
    private readonly BookingService _bookingService;
    private readonly CatalogService _catalog;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public HisSyncService(
        ISlotRepository slots,
        IAppointmentRepository appointments,
        BookingService bookingService,
        CatalogService catalog,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock)
    {
        _slots = slots;
        _appointments = appointments;
        _bookingService = bookingService;
        _catalog = catalog;
        _audit = audit;
        _uow = uow;
        _clock = clock;
    }

    public async Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> HandleDoctorAbsenceAsync(
        int doctorId, DateOnly fromDate, DateOnly toDate, bool autoCancelAndRefund, string? reason, string? actorUserId, CancellationToken ct = default)
    {
        if (toDate < fromDate)
            return ServiceResult<(int, int)>.Fail("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        var fromUtc = _clock.FromVnTime(fromDate.ToDateTime(TimeOnly.MinValue));
        var toUtc = _clock.FromVnTime(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var slots = await _slots.GetSlotsForDoctorRangeAsync(doctorId, fromUtc, toUtc, ct);
        int blocked = 0;
        foreach (var s in slots)
        {
            if (s.Status != SlotStatus.BLOCKED)
            {
                s.Status = SlotStatus.BLOCKED;
                blocked++;
            }
        }

        await _audit.LogAsync(actorUserId, "SCHEDULE_BLOCKED", nameof(Doctor), doctorId.ToString(),
            $"{fromDate:yyyy-MM-dd}..{toDate:yyyy-MM-dd};Blocked={blocked};Reason={reason}", ct);
        await _uow.SaveChangesAsync(ct);

        var affected = await _appointments.GetConfirmedByDoctorRangeAsync(doctorId, fromUtc, toUtc, ct);
        var (cancelled, flagged) = await ProcessAffectedAppointmentsAsync(
            affected, autoCancelAndRefund, string.IsNullOrWhiteSpace(reason) ? "Bác sĩ nghỉ đột xuất" : reason,
            actorUserId, nameof(Doctor), doctorId.ToString(), ct);

        return ServiceResult<(int, int)>.Ok((blocked, affected.Count),
            $"Đã khóa {blocked} khung giờ. Số lịch hẹn bị ảnh hưởng: {affected.Count}.{DescribeOutcome(cancelled, flagged)}");
    }

    /// <summary>Số lịch hẹn sắp tới còn hiệu lực của một ca, để quản trị viên biết trước khi hủy ca.</summary>
    public async Task<int> CountAffectedByScheduleAsync(int scheduleId, CancellationToken ct = default)
        => (await _appointments.GetActiveByScheduleAsync(scheduleId, _clock.UtcNow, ct)).Count;

    /// <summary>
    /// Hủy một ca làm việc và xử lý các lịch hẹn đã đặt trong ca giống như khi bác sĩ nghỉ đột xuất:
    /// tự hủy kèm hoàn 100% và SMS, hoặc đánh dấu để nhân viên liên hệ người bệnh.
    /// </summary>
    public async Task<ServiceResult<int>> CancelWorkScheduleAsync(
        int scheduleId, bool autoCancelAndRefund, string? reason, string? actorUserId, CancellationToken ct = default)
    {
        var cancelledSchedule = await _catalog.CancelWorkScheduleAsync(scheduleId, actorUserId, ct);
        if (!cancelledSchedule.Succeeded)
            return ServiceResult<int>.Fail(cancelledSchedule.ErrorMessage!);

        var affected = await _appointments.GetActiveByScheduleAsync(scheduleId, _clock.UtcNow, ct);
        var (cancelled, flagged) = await ProcessAffectedAppointmentsAsync(
            affected, autoCancelAndRefund, string.IsNullOrWhiteSpace(reason) ? "Bệnh viện hủy ca khám" : reason,
            actorUserId, nameof(WorkSchedule), scheduleId.ToString(), ct);

        return ServiceResult<int>.Ok(affected.Count, cancelledSchedule.SuccessMessage + DescribeOutcome(cancelled, flagged));
    }

    /// <summary>Tự hủy (nguồn HOSPITAL, hoàn 100%) hoặc đánh dấu lịch hẹn; lịch không tự hủy được cũng được đánh dấu để không bị bỏ sót.</summary>
    private async Task<(int Cancelled, int Flagged)> ProcessAffectedAppointmentsAsync(
        IReadOnlyList<Appointment> affected, bool autoCancelAndRefund, string reason,
        string? actorUserId, string entityName, string entityId, CancellationToken ct)
    {
        var toFlag = new List<Appointment>();
        int cancelled = 0;
        foreach (var appt in affected)
        {
            if (autoCancelAndRefund &&
                (await _bookingService.CancelAsync(appt.Code, CancelSource.HOSPITAL, reason, actorUserId ?? "HIS_SYNC", ct)).Succeeded)
                cancelled++;
            else
                toFlag.Add(appt);
        }

        if (toFlag.Count > 0)
        {
            var flaggedAt = _clock.UtcNow;
            foreach (var appt in toFlag)
                appt.DoctorAbsenceFlaggedAt ??= flaggedAt;

            await _audit.LogAsync(actorUserId, "DOCTOR_ABSENCE_MARKED_FOR_STAFF", entityName, entityId, $"AffectedCount={toFlag.Count}", ct);
            await _uow.SaveChangesAsync(ct);
        }

        return (cancelled, toFlag.Count);
    }

    private static string DescribeOutcome(int cancelled, int flagged)
    {
        var text = "";
        if (cancelled > 0)
            text += $" Đã hủy {cancelled} lịch hẹn, hoàn 100% tiền đã thu và gửi SMS cho người bệnh.";
        if (flagged > 0)
            text += $" {flagged} lịch hẹn đã được đánh dấu để nhân viên liên hệ người bệnh.";
        return text;
    }
}
