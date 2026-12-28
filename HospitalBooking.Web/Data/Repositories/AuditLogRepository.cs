using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class AuditLogRepository : IAuditLog
{
    private readonly BookingDbContext _db;
    private readonly IClock _clock;

    public AuditLogRepository(BookingDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task LogAsync(string? userId, string action, string? entityType = null, string? entityId = null, string? detail = null, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            At = _clock.UtcNow,
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Detail = detail is { Length: > 1000 } ? detail[..1000] : detail
        });
        return Task.CompletedTask;
    }

    public async Task<PagedResult<AuditLog>> GetPagedAsync(string? userId, string? action, string? entityType, DateTime? fromUtc, DateTime? toUtc, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(userId))
        {
            var term = userId.Trim();
            query = query.Where(a => a.UserId != null &&
                (a.UserId.Contains(term) || _db.Users.Any(u => u.Id == a.UserId && u.Email!.Contains(term))));
        }
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(a => a.Action.Contains(action.Trim()));
        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(a => a.EntityType == entityType.Trim());
        if (fromUtc.HasValue)
            query = query.Where(a => a.At >= fromUtc.Value);
        if (toUtc.HasValue)
            query = query.Where(a => a.At <= toUtc.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.At)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<AuditLog> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }
}
