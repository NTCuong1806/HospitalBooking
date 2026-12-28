using System.Text.Json;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

public record PaymentCallbackPayload(string OrderCode, string ProviderTxnId, decimal Amount, string Status, DateTime? PaidAt);

public class PaymentService
{
    private readonly IPaymentRepository _payments;
    private readonly IAppointmentRepository _appointments;
    private readonly ISlotRepository _slots;
    private readonly IRefundRepository _refunds;
    private readonly IOutbox _outbox;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;
    private readonly IPaymentGateway _gateway;
    private readonly NotificationService _notifications;

    public PaymentService(
        IPaymentRepository payments,
        IAppointmentRepository appointments,
        ISlotRepository slots,
        IRefundRepository refunds,
        IOutbox outbox,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock,
        IPaymentGateway gateway,
        NotificationService notifications)
    {
        _payments = payments;
        _appointments = appointments;
        _slots = slots;
        _refunds = refunds;
        _outbox = outbox;
        _audit = audit;
        _uow = uow;
        _clock = clock;
        _gateway = gateway;
        _notifications = notifications;
    }

    public async Task<ServiceResult<(Payment Payment, string RedirectUrl)>> CreatePaymentAsync(
        string appointmentCode, string userId, string returnUrl, CancellationToken ct = default)
    {
        var appt = await _appointments.GetByCodeAsync(appointmentCode, includeDetails: true, ct);
        if (appt is null)
            return ServiceResult<(Payment, string)>.Fail("Không tìm thấy lịch hẹn.");
        if (appt.Status != AppointmentStatus.SLOT_HELD)
            return ServiceResult<(Payment, string)>.Fail("Chỉ có thể thanh toán cho lịch đang giữ chỗ.");
        if (appt.HoldExpiresAt <= _clock.UtcNow)
            return ServiceResult<(Payment, string)>.Fail("Thời gian giữ chỗ đã hết.");

        var amount = appt.TimeSlot!.Doctor!.Specialty!.ConsultationFee;
        var orderCode = $"PAY-{_clock.VnToday:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        var payment = new Payment
        {
            AppointmentId = appt.Id,
            OrderCode = orderCode,
            Amount = amount,
            Status = PaymentStatus.PENDING,
            CreatedAt = _clock.UtcNow
        };

        await _payments.AddAsync(payment, ct);
        await _uow.SaveChangesAsync(ct);

        var gwResult = await _gateway.CreatePaymentAsync(orderCode, amount, returnUrl, ct);
        return ServiceResult<(Payment, string)>.Ok((payment, gwResult.RedirectUrl));
    }

    public Task<Payment?> GetByOrderCodeAsync(string orderCode, CancellationToken ct = default)
        => _payments.GetByOrderCodeAsync(orderCode, includeAppointment: true, ct);

    public Task<IReadOnlyList<Payment>> GetByPatientIdAsync(int patientId, CancellationToken ct = default)
        => _payments.GetByPatientIdAsync(patientId, ct);

    public async Task<(int HttpStatus, string Message)> HandleCallbackAsync(
        string rawBody, string? signatureHeader, PaymentCallbackPayload payload, CancellationToken ct = default)
    {
        if (!_gateway.VerifySignature(rawBody, signatureHeader))
        {
            await _audit.LogAsync(null, "PAYMENT_INVALID_SIGNATURE", nameof(Payment), payload.OrderCode, "Invalid HMAC signature", ct);
            await _uow.SaveChangesAsync(ct);
            return (400, "Chữ ký không hợp lệ.");
        }

        return await ProcessVerifiedOutcomeAsync(payload, rawBody, ct);
    }

    public async Task<(int HttpStatus, string Message)> ProcessVerifiedOutcomeAsync(
        PaymentCallbackPayload payload, string rawBody, CancellationToken ct = default)
    {
        var payment = await _payments.GetByOrderCodeAsync(payload.OrderCode, includeAppointment: false, ct);
        if (payment is null)
            return (404, "Không tìm thấy giao dịch.");

        if (payment.Amount != payload.Amount)
        {
            await _audit.LogAsync(null, "PAYMENT_AMOUNT_MISMATCH", nameof(Payment), payload.OrderCode, $"Expected={payment.Amount};Actual={payload.Amount}", ct);
            await _uow.SaveChangesAsync(ct);
            return (400, "Số tiền không khớp.");
        }

        if (!string.IsNullOrWhiteSpace(payload.ProviderTxnId))
        {
            var dup = await _payments.GetByProviderTxnIdAsync(payload.ProviderTxnId, ct);
            if (dup is not null)
                return (200, "Giao dịch đã được ghi nhận trước đó.");
        }

        if (payment.Status != PaymentStatus.PENDING)
            return (200, "Giao dịch đã được xử lý.");

        var now = _clock.UtcNow;
        await using var tx = await _uow.BeginTransactionAsync(ct);

        // Callback gửi lại hoặc tác vụ đối soát có thể đến cùng lúc: chỉ lượt giành được giao dịch mới xử lý tiếp
        if (!await _payments.TryClaimPendingAsync(payment.Id, rawBody, ct))
            return (200, "Giao dịch đã được xử lý.");

        // Đọc lịch hẹn sau khi đã giành được giao dịch để có trạng thái mới nhất
        await _payments.GetByOrderCodeAsync(payload.OrderCode, includeAppointment: true, ct);
        var appt = payment.Appointment!;
        var slot = appt.TimeSlot!;

        payment.RawCallback = rawBody;
        payment.ProviderTxnId = string.IsNullOrWhiteSpace(payload.ProviderTxnId) ? null : payload.ProviderTxnId.Trim();

        if (string.Equals(payload.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            payment.PaidAt = payload.PaidAt ?? now;

            var holder = appt.CreatedByUserId ?? "";
            var wasExpired = appt.Status == AppointmentStatus.EXPIRED;
            bool canConfirm;
            if (appt.Status == AppointmentStatus.SLOT_HELD && appt.HoldExpiresAt > now)
            {
                canConfirm = await _slots.MarkSlotBookedAsync(slot.Id, holder, now, ct);
            }
            else if (appt.Status is AppointmentStatus.SLOT_HELD or AppointmentStatus.EXPIRED)
            {
                // Callback muộn: vẫn xác nhận nếu khung chưa bị người khác giữ hoặc đặt (đặc tả I05)
                canConfirm = await _slots.TryBookLatePaymentSlotAsync(slot.Id, holder, now, ct);
            }
            else
            {
                canConfirm = false;
            }

            if (canConfirm)
            {
                payment.Status = PaymentStatus.SUCCESS;
                appt.Status = AppointmentStatus.CONFIRMED;
                appt.ConfirmedAt = now;

                await _outbox.AddAsync(new OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = OutboxType.HIS_APPOINTMENT,
                    AggregateId = appt.Id,
                    Payload = HisPayload.Confirmed(appt, payment.OrderCode, _clock),
                    Status = OutboxStatus.PENDING,
                    NextAttemptAt = now,
                    CreatedAt = now
                }, ct);

                await _notifications.EnqueueConfirmationAsync(
                    appt, appt.Patient!.Phone, appt.Patient.FullName, slot.StartAt,
                    $"{slot.Doctor?.Title} {slot.Doctor?.FullName}".Trim(), ct);

                await _audit.LogAsync(appt.CreatedByUserId, "PAYMENT_SUCCESS", nameof(Payment), payment.OrderCode, $"Txn={payment.ProviderTxnId}", ct);
                await _audit.LogAsync(appt.CreatedByUserId, "APPT_CONFIRMED", nameof(Appointment), appt.Code, null, ct);
                if (wasExpired)
                    await _audit.LogAsync(appt.CreatedByUserId, "LATE_PAYMENT_CONFIRMED", nameof(Appointment), appt.Code, null, ct);
            }
            else
            {
                // RB-12: Khung giờ đã có người khác đặt -> tạo hoàn tiền 100% LATE_PAYMENT
                if (appt.Status == AppointmentStatus.SLOT_HELD)
                {
                    appt.Status = AppointmentStatus.EXPIRED;
                    await _slots.ReleaseHeldSlotAsync(slot.Id, appt.CreatedByUserId, ct);
                }
                payment.Status = PaymentStatus.REFUND_REQUIRED;
                var refund = new Refund
                {
                    PaymentId = payment.Id,
                    AppointmentId = appt.Id,
                    Amount = payment.Amount,
                    Percent = 100,
                    Reason = RefundReason.LATE_PAYMENT,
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

                await _notifications.EnqueueLatePaymentAsync(appt, appt.Patient!.Phone, refund.Amount, ct);

                await _audit.LogAsync(appt.CreatedByUserId, "LATE_PAYMENT_REFUND_CREATED", nameof(Refund), refund.Id.ToString(), $"Order={payment.OrderCode}", ct);
            }
        }
        else
        {
            payment.Status = PaymentStatus.FAILED;
            if (appt.Status == AppointmentStatus.SLOT_HELD)
            {
                appt.Status = AppointmentStatus.FAILED;
                await _slots.ReleaseHeldSlotAsync(slot.Id, null, ct);
            }
            await _audit.LogAsync(appt.CreatedByUserId, "PAYMENT_FAILED", nameof(Payment), payment.OrderCode, payload.Status, ct);
        }

        await _uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (200, "OK");
    }

    public async Task<int> ReconcilePendingPaymentsAsync(CancellationToken ct = default)
    {
        var cutoff = _clock.UtcNow.AddMinutes(-2);
        var pendings = await _payments.GetPendingOlderThanAsync(cutoff, ct);
        int processed = 0;

        foreach (var p in pendings)
        {
            var status = await _gateway.QueryStatusAsync(p.OrderCode, ct);
            if (status.Status == "SUCCESS" || status.Status == "FAILED")
            {
                var payload = new PaymentCallbackPayload(p.OrderCode, status.ProviderTxnId ?? $"RECON-{p.OrderCode}", p.Amount, status.Status, status.PaidAtUtc);
                await ProcessVerifiedOutcomeAsync(payload, JsonSerializer.Serialize(payload), ct);
                processed++;
            }
        }
        return processed;
    }
}
