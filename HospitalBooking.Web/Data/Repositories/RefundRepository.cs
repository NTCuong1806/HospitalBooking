using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class RefundRepository : IRefundRepository
{
    private readonly BookingDbContext _db;
    private readonly IClock _clock;

    public RefundRepository(BookingDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<Refund?> GetByIdAsync(int id, bool includeDetails = true, CancellationToken ct = default)
    {
        var query = _db.Refunds.AsQueryable();
        if (includeDetails)
        {
            query = query
                .Include(r => r.Payment)
                .Include(r => r.Appointment).ThenInclude(a => a!.Patient);
        }
        return query.FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public Task<Refund?> GetByPaymentAndReasonAsync(int paymentId, RefundReason reason, CancellationToken ct = default)
        => _db.Refunds.FirstOrDefaultAsync(r => r.PaymentId == paymentId && r.Reason == reason &&
            (r.Status == RefundStatus.PENDING || r.Status == RefundStatus.SUCCESS), ct);

    public async Task<IReadOnlyList<Refund>> GetByPatientIdAsync(int patientId, CancellationToken ct = default)
        => await _db.Refunds.AsNoTracking()
            .Include(r => r.Appointment)
            .Where(r => r.Appointment!.PatientId == patientId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

    public async Task<PagedResult<Refund>> GetPagedAsync(RefundStatus? status, RefundReason? reason, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Refunds.AsNoTracking()
            .Include(r => r.Payment)
            .Include(r => r.Appointment).ThenInclude(a => a!.Patient)
            .AsQueryable();

        if (status.HasValue)
            query = query.Where(r => r.Status == status.Value);
        if (reason.HasValue)
            query = query.Where(r => r.Reason == reason.Value);
        if (fromDate.HasValue)
        {
            var fromUtc = _clock.FromVnTime(fromDate.Value.ToDateTime(TimeOnly.MinValue));
            query = query.Where(r => r.CreatedAt >= fromUtc);
        }
        if (toDate.HasValue)
        {
            var toUtc = _clock.FromVnTime(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
            query = query.Where(r => r.CreatedAt < toUtc);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Refund> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public Task AddAsync(Refund refund, CancellationToken ct = default)
    {
        _db.Refunds.Add(refund);
        return Task.CompletedTask;
    }
}
