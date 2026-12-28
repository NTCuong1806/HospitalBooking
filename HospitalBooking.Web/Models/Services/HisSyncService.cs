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
    private readonly NotificationService _notifications;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public HisSyncService(
        ISlotRepository slots,
        IAppointmentRepository appointments,
        BookingService bookingService,
        CatalogService catalog,
        NotificationService notifications,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock)
    {
        _slots = slots;
        _appointments = appointments;
        _bookingService = bookingService;
        _catalog = catalog;
        _notifications = notifications;
        _audit = audit;
        _uow = uow;
        _clock = clock;
    }

    /// <summary>Báo nghỉ theo khoảng ngày (cả ngày bắt đầu và ngày kết thúc); dùng cho bác sĩ và cho HIS.</summary>
    public Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> HandleDoctorAbsenceAsync(
        int doctorId, DateOnly fromDate, DateOnly toDate, bool autoCancelAndRefund, string? reason, string? actorUserId, CancellationToken ct = default)
        => HandleAbsenceAsync(doctorId, RangeOf(fromDate, toDate), autoCancelAndRefund, reason, actorUserId, ct);

    /// <summary>Báo nghỉ đúng một ca của bác sĩ; các ca khác trong ngày giữ nguyên.</summary>
    public async Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> HandleDoctorShiftAbsenceAsync(
        int doctorId, int scheduleId, bool autoCancelAndRefund, string? reason, string? actorUserId, CancellationToken ct = default)
        => await HandleAbsenceAsync(doctorId, await ShiftOfAsync(doctorId, scheduleId, ct), autoCancelAndRefund, reason, actorUserId, ct);

    /// <summary>Xem trước báo nghỉ theo khoảng ngày: số khung giờ sẽ khóa và số lịch hẹn bị ảnh hưởng, chưa thay đổi gì.</summary>
    public Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> PreviewDoctorAbsenceAsync(
        int doctorId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
        => PreviewAbsenceAsync(doctorId, RangeOf(fromDate, toDate), ct);

    /// <summary>Xem trước báo nghỉ một ca.</summary>
    public async Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> PreviewDoctorShiftAbsenceAsync(
        int doctorId, int scheduleId, CancellationToken ct = default)
        => await PreviewAbsenceAsync(doctorId, await ShiftOfAsync(doctorId, scheduleId, ct), ct);

    private sealed record AbsencePeriod(DateTime FromUtc, DateTime ToUtc, string Label);

    private ServiceResult<AbsencePeriod> RangeOf(DateOnly fromDate, DateOnly toDate)
        => toDate < fromDate
            ? ServiceResult<AbsencePeriod>.Fail("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.")
            : UpcomingPeriod(fromDate.ToDateTime(TimeOnly.MinValue), toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), $"{fromDate:yyyy-MM-dd}..{toDate:yyyy-MM-dd}");

    private async Task<ServiceResult<AbsencePeriod>> ShiftOfAsync(int doctorId, int scheduleId, CancellationToken ct)
    {
        var schedule = await _catalog.GetWorkScheduleByIdAsync(scheduleId, ct: ct);
        if (schedule is null || schedule.DoctorId != doctorId || schedule.Status != WorkScheduleStatus.ACTIVE)
            return ServiceResult<AbsencePeriod>.Fail("Không tìm thấy ca làm việc của bác sĩ.");

        return UpcomingPeriod(schedule.WorkDate.ToDateTime(schedule.StartTime), schedule.WorkDate.ToDateTime(schedule.EndTime),
            $"Shift={scheduleId};{schedule.WorkDate:yyyy-MM-dd} {schedule.StartTime:HH:mm}-{schedule.EndTime:HH:mm}");
    }

    /// <summary>Phần đã qua của kỳ nghỉ được bỏ qua, để không hủy và hoàn tiền lịch đã khám xong trong ngày.</summary>
    private ServiceResult<AbsencePeriod> UpcomingPeriod(DateTime fromVn, DateTime toVn, string label)
    {
        var now = _clock.UtcNow;
        var fromUtc = _clock.FromVnTime(fromVn);
        var toUtc = _clock.FromVnTime(toVn);
        return toUtc <= now
            ? ServiceResult<AbsencePeriod>.Fail("Thời gian báo nghỉ đã qua.")
            : ServiceResult<AbsencePeriod>.Ok(new AbsencePeriod(fromUtc < now ? now : fromUtc, toUtc, label));
    }

    private async Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> PreviewAbsenceAsync(
        int doctorId, ServiceResult<AbsencePeriod> period, CancellationToken ct)
    {
        if (!period.Succeeded)
            return ServiceResult<(int, int)>.Fail(period.ErrorMessage!);

        var (fromUtc, toUtc, _) = period.Data!;
        var slots = await _slots.GetSlotsForDoctorRangeAsync(doctorId, fromUtc, toUtc, ct);
        var affected = await _appointments.GetConfirmedByDoctorRangeAsync(doctorId, fromUtc, toUtc, ct);
        return ServiceResult<(int, int)>.Ok((slots.Count(s => s.Status != SlotStatus.BLOCKED), affected.Count));
    }

    private async Task<ServiceResult<(int BlockedSlots, int AffectedAppointments)>> HandleAbsenceAsync(
        int doctorId, ServiceResult<AbsencePeriod> period, bool autoCancelAndRefund, string? reason, string? actorUserId, CancellationToken ct)
    {
        if (!period.Succeeded)
            return ServiceResult<(int, int)>.Fail(period.ErrorMessage!);

        var (fromUtc, toUtc, label) = period.Data!;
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

        await _audit.LogAsync(actorUserId, "SCHEDULE_BLOCKED", nameof(Doctor), doctorId.ToString(), $"{label};Blocked={blocked};Reason={reason}", ct);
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
    /// tự hủy kèm hoàn 100% và SMS, hoặc đánh dấu, gửi SMS báo trước để nhân viên liên hệ người bệnh.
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
            foreach (var appt in toFlag.Where(a => a.DoctorAbsenceFlaggedAt is null))
            {
                appt.DoctorAbsenceFlaggedAt = flaggedAt;
                // Lịch mới giữ chỗ chưa phải lịch hẹn đã đặt; nếu người bệnh vẫn trả tiền thì luồng thanh toán muộn sẽ báo và hoàn 100%
                if (appt.Status == AppointmentStatus.CONFIRMED)
                    await _notifications.EnqueueDoctorAbsenceAsync(appt, appt.Patient!.Phone, appt.TimeSlot!.StartAt, ct);
            }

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
            text += $" {flagged} lịch hẹn đã được đánh dấu để nhân viên gọi người bệnh; lịch đã xác nhận được gửi SMS báo trước.";
        return text;
    }
}
