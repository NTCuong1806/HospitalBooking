using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class OutboxRepository : IOutbox
{
    private readonly BookingDbContext _db;

    public OutboxRepository(BookingDbContext db) => _db = db;

    public Task AddAsync(OutboxMessage message, CancellationToken ct = default)
    {
        _db.OutboxMessages.Add(message);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<OutboxMessage>> DequeuePendingBatchAsync(int batchSize, DateTime nowUtc, CancellationToken ct = default)
    {
        return await _db.OutboxMessages
            .FromSqlInterpolated($@"
                SELECT TOP ({batchSize}) *
                FROM OutboxMessages WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE Status = 'PENDING' AND NextAttemptAt <= {nowUtc}
                ORDER BY Priority, Id")
            .ToListAsync(ct);
    }

    public async Task<PagedResult<OutboxMessage>> GetPagedAsync(OutboxStatus? status, OutboxType? type, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.OutboxMessages.AsNoTracking().AsQueryable();
        if (status.HasValue)
            query = query.Where(o => o.Status == status.Value);
        if (type.HasValue)
            query = query.Where(o => o.Type == type.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<OutboxMessage> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public Task<OutboxMessage?> GetByIdAsync(long id, CancellationToken ct = default)
        => _db.OutboxMessages.FirstOrDefaultAsync(o => o.Id == id, ct);
}
