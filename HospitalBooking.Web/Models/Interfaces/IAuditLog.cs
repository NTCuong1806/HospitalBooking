using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;

namespace HospitalBooking.Web.Models.Interfaces;

public interface IAuditLog
{
    Task LogAsync(string? userId, string action, string? entityType = null, string? entityId = null, string? detail = null, CancellationToken ct = default);
    Task<PagedResult<AuditLog>> GetPagedAsync(string? userId, string? action, string? entityType, DateTime? fromUtc, DateTime? toUtc, int page, int pageSize, CancellationToken ct = default);
}
