using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class ReportRepository : IReportRepository
{
    private readonly BookingDbContext _db;
    private readonly IClock _clock;

    public ReportRepository(BookingDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var total = await _db.Appointments.AsNoTracking()
            .CountAsync(a => a.CreatedAt >= fromUtc && a.CreatedAt < toUtc, ct);

        var confirmed = await _db.Appointments.AsNoTracking()
            .CountAsync(a => a.CreatedAt >= fromUtc && a.CreatedAt < toUtc && a.Status == AppointmentStatus.CONFIRMED, ct);

        var totalPaid = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= fromUtc && p.PaidAt < toUtc &&
                        (p.Status == PaymentStatus.SUCCESS || p.Status == PaymentStatus.PARTIALLY_REFUNDED || p.Status == PaymentStatus.REFUNDED))
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var totalRefunded = await _db.Refunds.AsNoTracking()
            .Where(r => r.ProcessedAt >= fromUtc && r.ProcessedAt < toUtc && r.Status == RefundStatus.SUCCESS)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

        var pendingOrFailedRefunds = await _db.Refunds.AsNoTracking()
            .CountAsync(r => r.Status == RefundStatus.PENDING || r.Status == RefundStatus.FAILED, ct);

        return new DashboardSummaryDto(total, confirmed, Math.Max(0, totalPaid - totalRefunded), pendingOrFailedRefunds);
    }

    public async Task<IReadOnlyList<DailyCountDto>> GetAppointmentsByDayAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var raw = await _db.Appointments.AsNoTracking()
            .Where(a => a.TimeSlot!.StartAt >= fromUtc && a.TimeSlot.StartAt < toUtc)
            .Select(a => a.TimeSlot!.StartAt)
            .ToListAsync(ct);

        return raw
            .GroupBy(dt => DateOnly.FromDateTime(_clock.ToVnTime(dt)))
            .OrderBy(g => g.Key)
            .Select(g => new DailyCountDto(g.Key, g.Count()))
            .ToList();
    }

    public async Task<IReadOnlyList<SpecialtyCountDto>> GetAppointmentsBySpecialtyAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var rows = await _db.Appointments.AsNoTracking()
            .Where(a => a.TimeSlot!.StartAt >= fromUtc && a.TimeSlot.StartAt < toUtc)
            .GroupBy(a => a.TimeSlot!.Doctor!.Specialty!.Name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ToListAsync(ct);
        return rows.Select(x => new SpecialtyCountDto(x.Name, x.Count)).ToList();
    }

    public async Task<IReadOnlyList<StatusCountDto>> GetAppointmentsByStatusAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var rows = await _db.Appointments.AsNoTracking()
            .Where(a => a.TimeSlot!.StartAt >= fromUtc && a.TimeSlot.StartAt < toUtc)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ToListAsync(ct);
        return rows.Select(x => new StatusCountDto(x.Status.ToString(), x.Count)).ToList();
    }

    public async Task<IReadOnlyList<DoctorFillRateDto>> GetDoctorFillRatesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var rows = await _db.TimeSlots.AsNoTracking()
            .Where(s => s.StartAt >= fromUtc && s.StartAt < toUtc)
            .GroupBy(s => new { s.DoctorId, s.Doctor!.FullName, SpecialtyName = s.Doctor.Specialty!.Name })
            .Select(g => new { g.Key.FullName, g.Key.SpecialtyName, Total = g.Count(), Booked = g.Count(s => s.Status == SlotStatus.BOOKED) })
            .OrderByDescending(x => x.Booked)
            .Take(15)
            .ToListAsync(ct);
        return rows.Select(x => new DoctorFillRateDto(x.FullName, x.SpecialtyName, x.Total, x.Booked)).ToList();
    }
}
