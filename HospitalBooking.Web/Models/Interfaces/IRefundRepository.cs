using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Interfaces;

public interface IRefundRepository
{
    Task<Refund?> GetByIdAsync(int id, bool includeDetails = true, CancellationToken ct = default);
    Task<Refund?> GetByPaymentAndReasonAsync(int paymentId, RefundReason reason, CancellationToken ct = default);
    Task<IReadOnlyList<Refund>> GetByPatientIdAsync(int patientId, CancellationToken ct = default);
    Task<PagedResult<Refund>> GetPagedAsync(RefundStatus? status, RefundReason? reason, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default);
    Task AddAsync(Refund refund, CancellationToken ct = default);
}
