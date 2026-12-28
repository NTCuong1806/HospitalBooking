using System.Text.Json;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

public class RefundService
{
    private readonly IRefundRepository _refunds;
    private readonly IOutbox _outbox;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;
    private readonly IPaymentGateway _gateway;
    private readonly NotificationService _notifications;

    public RefundService(
        IRefundRepository refunds,
        IOutbox outbox,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock,
        IPaymentGateway gateway,
        NotificationService notifications)
    {
        _refunds = refunds;
        _outbox = outbox;
        _audit = audit;
        _uow = uow;
        _clock = clock;
        _gateway = gateway;
        _notifications = notifications;
    }

    public Task<IReadOnlyList<Refund>> GetByPatientIdAsync(int patientId, CancellationToken ct = default)
        => _refunds.GetByPatientIdAsync(patientId, ct);

    public Task<PagedResult<Refund>> GetPagedAsync(RefundStatus? status, RefundReason? reason, DateOnly? fromDate, DateOnly? toDate, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _refunds.GetPagedAsync(status, reason, fromDate, toDate, Math.Max(1, page), pageSize, ct);

    public async Task<ServiceResult> ExecuteGatewayRefundAsync(int refundId, CancellationToken ct = default)
    {
        var refund = await _refunds.GetByIdAsync(refundId, includeDetails: true, ct);
        if (refund is null)
            return ServiceResult.Fail("Không tìm thấy yêu cầu hoàn tiền.");
        if (refund.Status == RefundStatus.SUCCESS)
            return ServiceResult.Ok("Đã hoàn tiền trước đó.");

        var txnId = refund.Payment?.ProviderTxnId ?? string.Empty;
        refund.Attempts++;

        var res = await _gateway.RefundAsync(refund.Id, txnId, refund.Amount, ct);
        if (res.Succeeded)
        {
            refund.Status = RefundStatus.SUCCESS;
            refund.ProviderRefundId = res.ProviderRefundId;
            refund.ProcessedAt = _clock.UtcNow;
            refund.LastError = null;

            if (refund.Payment is not null)
            {
                refund.Payment.Status = refund.Percent >= 100
                    ? PaymentStatus.REFUNDED
                    : PaymentStatus.PARTIALLY_REFUNDED;
            }

            await NotifyRefundedAsync(refund, ct);
            await _audit.LogAsync(null, "REFUND_SUCCESS", nameof(Refund), refund.Id.ToString(), $"ProviderRefundId={res.ProviderRefundId}", ct);
            await _uow.SaveChangesAsync(ct);
            return ServiceResult.Ok("Hoàn tiền thành công.");
        }

        refund.LastError = res.ErrorMessage;
        await _uow.SaveChangesAsync(ct);
        return ServiceResult.Fail(res.ErrorMessage ?? "Hoàn tiền thất bại.");
    }

    private Task NotifyRefundedAsync(Refund refund, CancellationToken ct)
        => _notifications.EnqueueRefundAsync(refund.Appointment!, refund.Appointment!.Patient!.Phone, refund.Amount, refund.Percent, ct);

    public async Task MarkRefundFailedPermanentlyAsync(int refundId, string error, CancellationToken ct = default)
    {
        var refund = await _refunds.GetByIdAsync(refundId, includeDetails: false, ct);
        if (refund is null || refund.Status == RefundStatus.SUCCESS)
            return;

        refund.Status = RefundStatus.FAILED;
        refund.LastError = error;
        await _audit.LogAsync(null, "REFUND_FAILED", nameof(Refund), refund.Id.ToString(), error, ct);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<ServiceResult> RetryAsync(int refundId, string actorUserId, CancellationToken ct = default)
    {
        var refund = await _refunds.GetByIdAsync(refundId, includeDetails: true, ct);
        if (refund is null)
            return ServiceResult.Fail("Không tìm thấy yêu cầu hoàn tiền.");
        if (refund.Status == RefundStatus.SUCCESS)
            return ServiceResult.Fail("Yêu cầu này đã hoàn tiền thành công.");

        var now = _clock.UtcNow;
        refund.Status = RefundStatus.PENDING;
        refund.LastError = null;

        await _outbox.AddAsync(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = OutboxType.PAYMENT_REFUND,
            AggregateId = refund.AppointmentId,
            Payload = JsonSerializer.Serialize(new { RefundId = refund.Id, refund.Payment?.ProviderTxnId, refund.Amount }),
            Status = OutboxStatus.PENDING,
            NextAttemptAt = now,
            CreatedAt = now
        }, ct);

        await _audit.LogAsync(actorUserId, "REFUND_RETRY_REQUESTED", nameof(Refund), refund.Id.ToString(), null, ct);
        await _uow.SaveChangesAsync(ct);
        return ServiceResult.Ok("Đã đưa yêu cầu hoàn tiền vào hàng đợi thử lại.");
    }

    public async Task<ServiceResult> MarkManualRefundedAsync(int refundId, string note, string actorUserId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(note))
            return ServiceResult.Fail("Vui lòng nhập ghi chú xác nhận đã hoàn tiền thủ công.");

        var refund = await _refunds.GetByIdAsync(refundId, includeDetails: true, ct);
        if (refund is null)
            return ServiceResult.Fail("Không tìm thấy yêu cầu hoàn tiền.");
        if (refund.Status == RefundStatus.SUCCESS)
            return ServiceResult.Fail("Yêu cầu này đã hoàn tiền thành công.");

        refund.Status = RefundStatus.SUCCESS;
        refund.ProviderRefundId = $"MANUAL-{refund.Id}";
        refund.ProcessedAt = _clock.UtcNow;
        refund.LastError = note.Trim();

        if (refund.Payment is not null)
        {
            refund.Payment.Status = refund.Percent >= 100
                ? PaymentStatus.REFUNDED
                : PaymentStatus.PARTIALLY_REFUNDED;
        }

        await NotifyRefundedAsync(refund, ct);
        await _audit.LogAsync(actorUserId, "REFUND_MANUAL_COMPLETED", nameof(Refund), refund.Id.ToString(), note.Trim(), ct);
        await _uow.SaveChangesAsync(ct);
        return ServiceResult.Ok("Đã đánh dấu hoàn tiền thủ công.");
    }
}
