using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Interfaces;

public interface IOutbox
{
    Task AddAsync(OutboxMessage message, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxMessage>> DequeuePendingBatchAsync(int batchSize, DateTime nowUtc, CancellationToken ct = default);
    Task<PagedResult<OutboxMessage>> GetPagedAsync(OutboxStatus? status, OutboxType? type, int page, int pageSize, CancellationToken ct = default);
    Task<OutboxMessage?> GetByIdAsync(long id, CancellationToken ct = default);
}
