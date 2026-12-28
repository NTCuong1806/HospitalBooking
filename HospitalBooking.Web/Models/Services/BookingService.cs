using System.Text.Json;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Models.Services;

public class BookingService
{
    private readonly SlotService _slotService;
    private readonly ISlotRepository _slots;
    private readonly IAppointmentRepository _appointments;
    private readonly IPaymentRepository _payments;
    private readonly IRefundRepository _refunds;
    private readonly IPatientRepository _patients;
    private readonly IOutbox _outbox;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;
    private readonly NotificationService _notifications;
    private readonly BookingOptions _bookingOptions;
    private readonly RefundOptions _refundOptions;

    public BookingService(
        SlotService slotService,
        ISlotRepository slots,
        IAppointmentRepository appointments,
        IPaymentRepository payments,
        IRefundRepository refunds,
        IPatientRepository patients,
        IOutbox outbox,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock,
        NotificationService notifications,
        IOptions<BookingOptions> bookingOptions,
        IOptions<RefundOptions> refundOptions)
    {
        _slotService = slotService;
        _slots = slots;
        _appointments = appointments;
        _payments = payments;
        _refunds = refunds;
        _patients = patients;
        _outbox = outbox;
        _audit = audit;
        _uow = uow;
        _clock = clock;
        _notifications = notifications;
        _bookingOptions = bookingOptions.Value;
        _refundOptions = refundOptions.Value;
    }

    public async Task<ServiceResult<Appointment>> StartHoldAsync(
        int slotId, string userId, int? patientId, Channel channel, CancellationToken ct = default)
    {
        var slot = await _slots.GetByIdWithDetailsAsync(slotId, ct);
        if (slot is null)
            return ServiceResult<Appointment>.Fail("Không tìm thấy khung giờ.");

        var now = _clock.UtcNow;
        if (slot.StartAt <= now)
            return ServiceResult<Appointment>.Fail("Khung giờ này đã qua thời gian khám.");

        if (channel != Channel.COUNTER && slot.Quota != SlotQuota.ONLINE)
            return ServiceResult<Appointment>.Fail("Khung giờ này chỉ dành cho đặt tại quầy tiếp nhận.");

        Patient? patient = patientId.HasValue
            ? await _patients.GetByIdAsync(patientId.Value, ct)
            : await _patients.GetByUserIdAsync(userId, ct);

        if (patient is null)
            return ServiceResult<Appointment>.Fail("Vui lòng hoàn thiện hồ sơ người bệnh trước khi đặt lịch.");
        if (!patient.IsProfileComplete)
            return ServiceResult<Appointment>.Fail(PatientService.IncompleteProfileMessage);

        if (await _appointments.HasOverlappingActiveAppointmentAsync(patient.Id, slot.StartAt, slot.EndAt, null, ct))
            return ServiceResult<Appointment>.Fail("Bạn đã có một lịch hẹn khác trùng khoảng thời gian này.");

        await using var tx = await _uow.BeginTransactionAsync(ct);

        var (held, heldUntil) = await _slotService.TryHoldAsync(slotId, userId, ct);
        if (!held)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<Appointment>.Fail("Khung giờ vừa có người khác giữ, vui lòng chọn giờ khác.");
        }

        try
        {
            var code = await _appointments.GenerateUniqueCodeAsync(_clock.VnToday, ct);
            var appt = new Appointment
            {
                Code = code,
                PatientId = patient.Id,
                TimeSlotId = slotId,
                Status = AppointmentStatus.SLOT_HELD,
                Channel = channel,
                CreatedAt = now,
                CreatedByUserId = userId,
                HoldExpiresAt = heldUntil
            };

            await _appointments.AddAsync(appt, ct);
            await _audit.LogAsync(userId, "SLOT_HELD", nameof(Appointment), code, $"SlotId={slotId}", ct);
            await _uow.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return ServiceResult<Appointment>.Ok(appt);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<Appointment>.Fail("Khung giờ vừa có người khác giữ, vui lòng chọn giờ khác.");
        }
    }

    public async Task<ServiceResult> UpdateHoldDetailsAsync(string code, string? reason, string userId, CancellationToken ct = default)
    {
        var appt = await _appointments.GetByCodeAsync(code, includeDetails: false, ct);
        if (appt is null || appt.Status != AppointmentStatus.SLOT_HELD)
            return ServiceResult.Fail("Lịch hẹn không còn ở trạng thái giữ chỗ.");
        if (appt.HoldExpiresAt <= _clock.UtcNow)
            return ServiceResult.Fail("Thời gian giữ chỗ đã hết.");

        appt.Reason = reason?.Trim();
        await _uow.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }

    /// <summary>
    /// Kết thúc phiên kiosk (hết 60 giây không thao tác hoặc người dùng bấm kết thúc): nhả mọi khung giờ
    /// người này đang giữ từ kiosk. Giữ chỗ từ web hoặc tại quầy không bị ảnh hưởng.
    /// </summary>
    public async Task<int> ReleaseKioskHoldsAsync(string userId, CancellationToken ct = default)
    {
        int released = 0;
        foreach (var held in await _appointments.GetHeldByUserAsync(userId, Channel.KIOSK, ct))
        {
            if ((await ReleaseHoldAsync(held.Code, userId, "Phiên kiosk kết thúc trước khi thanh toán", ct)).Succeeded)
                released++;
        }
        return released;
    }

    public Task<ServiceResult> ReleaseHoldAsync(string code, string actorUserId, CancellationToken ct = default)
        => ReleaseHoldAsync(code, actorUserId, "Hủy giữ chỗ trước khi thanh toán", ct);

    private async Task<ServiceResult> ReleaseHoldAsync(string code, string actorUserId, string cancelReason, CancellationToken ct)
    {
        var appt = await _appointments.GetByCodeAsync(code, includeDetails: false, ct);
        if (appt is null)
            return ServiceResult.Fail("Không tìm thấy lịch hẹn.");
        if (appt.Status != AppointmentStatus.SLOT_HELD)
            return ServiceResult.Fail("Chỉ có thể hủy giữ chỗ khi lịch đang ở trạng thái SLOT_HELD.");

        await using var tx = await _uow.BeginTransactionAsync(ct);
        appt.Status = AppointmentStatus.CANCELLED;
        appt.CancelledAt = _clock.UtcNow;
        appt.CancelSource = CancelSource.PATIENT;
        appt.CancelReason = cancelReason;
        // Chỉ nhả khung do chính lịch này giữ; giữ chỗ quá hạn có thể đã được người khác giữ lại
        await _slots.ReleaseHeldSlotAsync(appt.TimeSlotId, appt.CreatedByUserId, ct);
        await _audit.LogAsync(actorUserId, "SLOT_RELEASED", nameof(Appointment), appt.Code, cancelReason, ct);
        if (!await _uow.TrySaveChangesAsync(ct))
        {
            await tx.RollbackAsync(ct);
            return ServiceResult.Fail("Lịch hẹn vừa được thay đổi, vui lòng tải lại.");
        }
        await tx.CommitAsync(ct);
        return ServiceResult.Ok("Đã hủy giữ chỗ.");
    }

    public Task<Appointment?> GetByCodeAsync(string code, CancellationToken ct = default)
        => _appointments.GetByCodeAsync(code, includeDetails: true, ct);

    public Task<PagedResult<Appointment>> GetPagedByPatientAsync(int patientId, AppointmentStatus? status, DateOnly? fromDate, DateOnly? toDate, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _appointments.GetPagedByPatientAsync(patientId, status, fromDate, toDate, Math.Max(1, page), pageSize, ct);

    public Task<PagedResult<Appointment>> GetPagedForStaffAsync(string? search, int? doctorId, int? specialtyId, AppointmentStatus? status, Channel? channel, DateOnly? fromDate, DateOnly? toDate, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _appointments.GetPagedForStaffAsync(search, doctorId, specialtyId, status, channel, fromDate, toDate, Math.Max(1, page), pageSize, ct);

    public RefundCalculationResult PreviewCancelRefund(Appointment appt, CancelSource source)
    {
        source = EffectiveCancelSource(appt, source);
        var successPayment = appt.Payments.FirstOrDefault(p => p.Status == PaymentStatus.SUCCESS);
        return RefundPolicy.Calculate(appt, appt.TimeSlot!.StartAt, successPayment, _clock.UtcNow, source, _refundOptions, _bookingOptions);
    }

    /// <summary>
    /// Nhân viên hủy hộ lịch đã đánh dấu (bác sĩ nghỉ hoặc hủy ca) là hủy do phía bệnh viện, nên hoàn 100%.
    /// </summary>
    private static CancelSource EffectiveCancelSource(Appointment appt, CancelSource source)
        => source == CancelSource.STAFF && appt.DoctorAbsenceFlaggedAt.HasValue ? CancelSource.HOSPITAL : source;

    public Task<ServiceResult> CancelAsync(string code, CancelSource source, string? reason, string actorUserId, CancellationToken ct = default)
        => RetryOnDeadlockAsync(() => CancelOnceAsync(code, source, reason, actorUserId, ct), ct);

    private async Task<ServiceResult> CancelOnceAsync(string code, CancelSource source, string? reason, string actorUserId, CancellationToken ct)
    {
        var appt = await _appointments.GetByCodeAsync(code, includeDetails: true, ct);
        if (appt is null)
            return ServiceResult.Fail("Không tìm thấy lịch hẹn.");

        if (!AppointmentStateMachine.CanTransition(appt.Status, AppointmentStatus.CANCELLED))
            return ServiceResult.Fail("Trạng thái lịch hẹn hiện tại không cho phép hủy.");

        source = EffectiveCancelSource(appt, source);

        var now = _clock.UtcNow;
        var payment = await _payments.GetLatestSuccessByAppointmentIdAsync(appt.Id, ct);
        var calc = RefundPolicy.Calculate(appt, appt.TimeSlot!.StartAt, payment, now, source, _refundOptions, _bookingOptions);
        if (!calc.Allowed)
            return ServiceResult.Fail(calc.Message);

        await using var tx = await _uow.BeginTransactionAsync(ct);

        if (appt.Status == AppointmentStatus.CONFIRMED)
        {
            var updated = await _appointments.TryUpdateConfirmedWithRowVersionAsync(
                appt.Id, appt.RowVersion, AppointmentStatus.CANCELLED, source, now, reason?.Trim(), ct);
            if (!updated)
            {
                await tx.RollbackAsync(ct);
                return ServiceResult.Fail("Lịch hẹn vừa được thay đổi, vui lòng tải lại.");
            }
            await _slots.ReleaseBookedSlotAsync(appt.TimeSlotId, ct);
        }
        else
        {
            appt.Status = AppointmentStatus.CANCELLED;
            appt.CancelSource = source;
            appt.CancelledAt = now;
            appt.CancelReason = reason?.Trim();
            await _slots.ReleaseHeldSlotAsync(appt.TimeSlotId, null, ct);
        }

        if (payment is not null && calc.Percent > 0 && calc.Amount > 0)
        {
            var refundReason = source switch
            {
                CancelSource.HOSPITAL => RefundReason.HOSPITAL_CANCEL,
                CancelSource.STAFF => RefundReason.STAFF_CANCEL,
                _ => RefundReason.PATIENT_CANCEL
            };

            var existingRefund = await _refunds.GetByPaymentAndReasonAsync(payment.Id, refundReason, ct);
            if (existingRefund is null)
            {
                var refund = new Refund
                {
                    PaymentId = payment.Id,
                    AppointmentId = appt.Id,
                    Amount = calc.Amount,
                    Percent = calc.Percent,
                    Reason = refundReason,
                    Status = RefundStatus.PENDING,
                    CreatedAt = now
                };
                await _refunds.AddAsync(refund, ct);
                await _uow.SaveChangesAsync(ct);

                await _outbox.AddAsync(new OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = OutboxType.PAYMENT_REFUND,
                    AggregateId = appt.Id,
                    Payload = JsonSerializer.Serialize(new { RefundId = refund.Id, payment.ProviderTxnId, refund.Amount }),
                    Status = OutboxStatus.PENDING,
                    NextAttemptAt = now,
                    CreatedAt = now
                }, ct);

                await _audit.LogAsync(actorUserId, "REFUND_REQUESTED", nameof(Refund), refund.Id.ToString(), $"Amount={calc.Amount};Percent={calc.Percent}", ct);
            }
        }

        if (appt.Status == AppointmentStatus.CONFIRMED || source != CancelSource.PATIENT || payment is not null)
        {
            await _outbox.AddAsync(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.HIS_CANCEL,
                AggregateId = appt.Id,
                Payload = HisPayload.Cancelled(appt, source, reason, _clock),
                Status = OutboxStatus.PENDING,
                NextAttemptAt = now,
                CreatedAt = now
            }, ct);

            await _notifications.EnqueueCancellationAsync(
                appt, appt.Patient!.Phone, appt.Patient.FullName, appt.TimeSlot.StartAt, source == CancelSource.HOSPITAL, ct);
        }

        await _audit.LogAsync(actorUserId, "APPT_CANCELLED", nameof(Appointment), appt.Code, $"Source={source};Refund={calc.Amount}", ct);
        await _uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ServiceResult.Ok(calc.Amount > 0
            ? $"Đã hủy lịch hẹn {appt.Code}. Yêu cầu hoàn tiền {calc.Amount:N0} ₫ ({calc.Percent}%) đang được xử lý."
            : $"Đã hủy lịch hẹn {appt.Code}.");
    }

    public ServiceResult ValidateRescheduleEligibility(Appointment appt)
    {
        if (appt.Status != AppointmentStatus.CONFIRMED)
            return ServiceResult.Fail("Chỉ lịch hẹn đã xác nhận mới được đổi lịch.");
        if (appt.RescheduleCount >= _refundOptions.MaxReschedules)
            return ServiceResult.Fail($"Bạn đã đổi lịch tối đa {_refundOptions.MaxReschedules} lần. Vui lòng hủy lịch và đặt lịch mới.");
        if ((appt.TimeSlot!.StartAt - _clock.UtcNow).TotalHours < _bookingOptions.CancelBeforeHours)
            return ServiceResult.Fail($"Không thể đổi lịch khi còn dưới {_bookingOptions.CancelBeforeHours} giờ trước giờ khám.");

        return ServiceResult.Ok();
    }

    public Task<ServiceResult> RescheduleAsync(string code, int newSlotId, string actorUserId, bool allowSharedQuota = false, CancellationToken ct = default)
        => RetryOnDeadlockAsync(() => RescheduleOnceAsync(code, newSlotId, actorUserId, allowSharedQuota, ct), ct);

    private async Task<ServiceResult> RescheduleOnceAsync(string code, int newSlotId, string actorUserId, bool allowSharedQuota, CancellationToken ct)
    {
        var appt = await _appointments.GetByCodeAsync(code, includeDetails: true, ct);
        if (appt is null)
            return ServiceResult.Fail("Không tìm thấy lịch hẹn.");

        var check = ValidateRescheduleEligibility(appt);
        if (!check.Succeeded)
            return check;

        var newSlot = await _slots.GetByIdWithDetailsAsync(newSlotId, ct);
        if (newSlot is null)
            return ServiceResult.Fail("Không tìm thấy khung giờ mới.");

        var now = _clock.UtcNow;
        if (newSlot.StartAt <= now)
            return ServiceResult.Fail("Khung giờ mới đã qua thời gian khám.");
        if (!allowSharedQuota && newSlot.Quota != SlotQuota.ONLINE)
            return ServiceResult.Fail("Khung giờ mới chỉ dành cho đặt tại quầy.");
        if (newSlot.Doctor!.SpecialtyId != appt.TimeSlot!.Doctor!.SpecialtyId)
            return ServiceResult.Fail("Đổi lịch chỉ áp dụng trong cùng chuyên khoa. Nếu muốn đổi chuyên khoa khác, vui lòng hủy lịch và đặt mới.");
        if (newSlot.Id == appt.TimeSlotId)
            return ServiceResult.Fail("Vui lòng chọn khung giờ khác khung giờ hiện tại.");

        if (await _appointments.HasOverlappingActiveAppointmentAsync(appt.PatientId, newSlot.StartAt, newSlot.EndAt, appt.Id, ct))
            return ServiceResult.Fail("Bạn đã có lịch hẹn khác trùng khoảng thời gian này.");

        await using var tx = await _uow.BeginTransactionAsync(ct);

        var (held, _) = await _slotService.TryHoldAsync(newSlotId, actorUserId, ct);
        if (!held)
        {
            await tx.RollbackAsync(ct);
            return ServiceResult.Fail("Khung giờ mới vừa có người khác giữ, vui lòng chọn giờ khác.");
        }

        try
        {
            var oldSlotId = appt.TimeSlotId;
            appt.TimeSlotId = newSlotId;
            appt.RescheduleCount++;
            appt.DoctorAbsenceFlaggedAt = null; // đã chuyển sang khung khác nên không còn bị ảnh hưởng


            if (!await _slots.MarkSlotBookedAsync(newSlotId, actorUserId, now, ct)) throw new InvalidOperationException("Khung giờ không còn được giữ.");
            await _slots.ReleaseBookedSlotAsync(oldSlotId, ct);

            await _outbox.AddAsync(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.HIS_APPOINTMENT,
                AggregateId = appt.Id,
                Payload = HisPayload.Rescheduled(appt, newSlot, _clock),
                Status = OutboxStatus.PENDING,
                NextAttemptAt = now,
                CreatedAt = now
            }, ct);

            await _notifications.EnqueueRescheduleAsync(
                appt, appt.Patient!.Phone, newSlot.StartAt, $"{newSlot.Doctor.Title} {newSlot.Doctor.FullName}".Trim(), ct);

            await _audit.LogAsync(actorUserId, "APPT_RESCHEDULED", nameof(Appointment), appt.Code, $"OldSlot={oldSlotId};NewSlot={newSlotId}", ct);
            await _uow.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return ServiceResult.Ok($"Đã đổi lịch {appt.Code} sang {_clock.ToVnTime(newSlot.StartAt):dd/MM/yyyy HH:mm} thành công.");
        }
        catch
        {
            await tx.RollbackAsync(ct);
            return ServiceResult.Fail("Không thể đổi lịch do xung đột dữ liệu, vui lòng thử lại.");
        }
    }

    public async Task<ServiceResult<Appointment>> ConfirmCashAtCounterAsync(string code, string staffUserId, CancellationToken ct = default)
    {
        var appt = await _appointments.GetByCodeAsync(code, includeDetails: true, ct);
        if (appt is null)
            return ServiceResult<Appointment>.Fail("Không tìm thấy lịch hẹn.");
        if (appt.Status != AppointmentStatus.SLOT_HELD)
            return ServiceResult<Appointment>.Fail("Lịch hẹn không còn ở trạng thái giữ chỗ.");

        var now = _clock.UtcNow;
        var amount = appt.TimeSlot!.Doctor!.Specialty!.ConsultationFee;

        if (appt.HoldExpiresAt <= now)
            return ServiceResult<Appointment>.Fail("Giữ chỗ đã hết hạn, vui lòng đặt lịch lại.");

        await using var tx = await _uow.BeginTransactionAsync(ct);

        // Khóa khung trước; nếu không còn do nhân viên này giữ thì không ghi thanh toán nào
        if (!await _slots.MarkSlotBookedAsync(appt.TimeSlotId, staffUserId, now, ct))
        {
            await tx.RollbackAsync(ct);
            return ServiceResult<Appointment>.Fail("Khung giờ không còn được giữ bởi bạn, không thể thu tiền mặt.");
        }

        var orderCode = $"CASH-{_clock.VnToday:yyyyMMdd}-{appt.Id:D6}";
        await _payments.AddAsync(new Payment
        {
            AppointmentId = appt.Id,
            OrderCode = orderCode,
            Amount = amount,
            Status = PaymentStatus.SUCCESS,
            ProviderTxnId = $"CASH-{Guid.NewGuid():N}"[..24],
            CreatedAt = now,
            PaidAt = now,
            RawCallback = $"Thu tiền mặt tại quầy bởi {staffUserId}"
        }, ct);

        appt.Status = AppointmentStatus.CONFIRMED;
        appt.ConfirmedAt = now;

        await _outbox.AddAsync(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = OutboxType.HIS_APPOINTMENT,
            AggregateId = appt.Id,
            Payload = HisPayload.Confirmed(appt, orderCode, _clock),
            Status = OutboxStatus.PENDING,
            NextAttemptAt = now,
            CreatedAt = now
        }, ct);

        await _notifications.EnqueueConfirmationAsync(
            appt, appt.Patient!.Phone, appt.Patient.FullName, appt.TimeSlot.StartAt,
            $"{appt.TimeSlot.Doctor.Title} {appt.TimeSlot.Doctor.FullName}".Trim(), ct);

        await _audit.LogAsync(staffUserId, "APPT_CONFIRMED_COUNTER", nameof(Appointment), appt.Code, $"Amount={amount}", ct);
        await _uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ServiceResult<Appointment>.Ok(appt, $"Đã xác nhận lịch {appt.Code} (thu tiền mặt tại quầy).");
    }

    /// <summary>
    /// Thử lại thao tác khi SQL Server chọn giao dịch làm nạn nhân deadlock (số lỗi 1205).
    /// Giao dịch đã được rollback nên chạy lại toàn bộ thao tác (đọc lại trạng thái mới nhất) là an toàn.
    /// Tối đa 3 lần thử; các lỗi khác được ném lại ngay.
    /// </summary>
    private static async Task<T> RetryOnDeadlockAsync<T>(Func<Task<T>> operation, CancellationToken ct, int maxAttempts = 3)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception ex) when (attempt < maxAttempts && IsDeadlockVictim(ex))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt), ct);
            }
        }
    }

    private static bool IsDeadlockVictim(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is SqlException sql && sql.Number == 1205)
                return true;
        return false;
    }
}
