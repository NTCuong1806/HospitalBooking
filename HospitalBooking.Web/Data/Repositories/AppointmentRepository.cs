using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class AppointmentRepository : IAppointmentRepository
{
    private readonly BookingDbContext _db;
    private readonly IClock _clock;

    public AppointmentRepository(BookingDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<Appointment?> GetByCodeAsync(string code, bool includeDetails = true, CancellationToken ct = default)
    {
        var query = _db.Appointments.AsQueryable();
        if (includeDetails)
        {
            query = query
                .Include(a => a.Patient)
                .Include(a => a.TimeSlot).ThenInclude(s => s!.Doctor).ThenInclude(d => d!.Specialty)
                .Include(a => a.TimeSlot).ThenInclude(s => s!.Room)
                .Include(a => a.Payments)
                .Include(a => a.Refunds);
        }
        return query.FirstOrDefaultAsync(a => a.Code == code, ct);
    }

    public Task<Appointment?> GetByIdAsync(int id, bool includeDetails = true, CancellationToken ct = default)
    {
        var query = _db.Appointments.AsQueryable();
        if (includeDetails)
        {
            query = query
                .Include(a => a.Patient)
                .Include(a => a.TimeSlot).ThenInclude(s => s!.Doctor).ThenInclude(d => d!.Specialty)
                .Include(a => a.TimeSlot).ThenInclude(s => s!.Room)
                .Include(a => a.Payments)
                .Include(a => a.Refunds);
        }
        return query.FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    public Task<bool> HasOverlappingActiveAppointmentAsync(int patientId, DateTime startAtUtc, DateTime endAtUtc, int? excludeAppointmentId = null, CancellationToken ct = default)
        => _db.Appointments.AnyAsync(a =>
            a.PatientId == patientId &&
            (!excludeAppointmentId.HasValue || a.Id != excludeAppointmentId.Value) &&
            (a.Status == AppointmentStatus.SLOT_HELD || a.Status == AppointmentStatus.CONFIRMED) &&
            a.TimeSlot!.StartAt < endAtUtc && startAtUtc < a.TimeSlot.EndAt, ct);

    public async Task<string> GenerateUniqueCodeAsync(DateOnly dateVn, CancellationToken ct = default)
    {
        var prefix = $"LH{dateVn:yyyyMMdd}-";
        var count = await _db.Appointments.CountAsync(a => a.Code.StartsWith(prefix), ct);
        for (int i = count + 1; i < count + 1000; i++)
        {
            var candidate = $"{prefix}{i:D4}";
            if (!await _db.Appointments.AnyAsync(a => a.Code == candidate, ct))
                return candidate;
        }
        return $"{prefix}{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
    }

    public Task AddAsync(Appointment appointment, CancellationToken ct = default)
    {
        _db.Appointments.Add(appointment);
        return Task.CompletedTask;
    }

    public async Task<bool> TryUpdateConfirmedWithRowVersionAsync(
        int id, byte[] rowVersion, AppointmentStatus newStatus,
        CancelSource? cancelSource, DateTime? cancelledAt, string? cancelReason, CancellationToken ct = default)
    {
        var rows = await _db.Appointments
            .Where(a => a.Id == id && a.Status == AppointmentStatus.CONFIRMED && a.RowVersion == rowVersion)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.Status, newStatus)
                .SetProperty(a => a.CancelSource, cancelSource)
                .SetProperty(a => a.CancelledAt, cancelledAt)
                .SetProperty(a => a.CancelReason, cancelReason), ct);

        return rows == 1;
    }

    public Task<int> ExpireHeldAppointmentsAsync(DateTime nowUtc, CancellationToken ct = default)
        => _db.Appointments
            .Where(a => a.Status == AppointmentStatus.SLOT_HELD && a.HoldExpiresAt <= nowUtc)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, AppointmentStatus.EXPIRED), ct);

    public async Task<PagedResult<Appointment>> GetPagedByPatientAsync(int patientId, AppointmentStatus? status, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Appointments.AsNoTracking()
            .Include(a => a.TimeSlot).ThenInclude(s => s!.Doctor).ThenInclude(d => d!.Specialty)
            .Include(a => a.TimeSlot).ThenInclude(s => s!.Room)
            .Where(a => a.PatientId == patientId);

        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);
        if (fromDate.HasValue)
        {
            var fromUtc = _clock.FromVnTime(fromDate.Value.ToDateTime(TimeOnly.MinValue));
            query = query.Where(a => a.TimeSlot!.StartAt >= fromUtc);
        }
        if (toDate.HasValue)
        {
            var toUtc = _clock.FromVnTime(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
            query = query.Where(a => a.TimeSlot!.StartAt < toUtc);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.Status == AppointmentStatus.CONFIRMED || a.Status == AppointmentStatus.SLOT_HELD)
            .ThenByDescending(a => a.TimeSlot!.StartAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Appointment> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<PagedResult<Appointment>> GetPagedForStaffAsync(string? search, int? doctorId, int? specialtyId, AppointmentStatus? status, Channel? channel, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Appointments.AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.TimeSlot).ThenInclude(s => s!.Doctor).ThenInclude(d => d!.Specialty)
            .Include(a => a.TimeSlot).ThenInclude(s => s!.Room)
            .Include(a => a.Payments)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(a => a.Code.Contains(term) || a.Patient!.FullName.Contains(term) || a.Patient.Phone.Contains(term));
        }
        if (doctorId.HasValue)
            query = query.Where(a => a.TimeSlot!.DoctorId == doctorId.Value);
        if (specialtyId.HasValue)
            query = query.Where(a => a.TimeSlot!.Doctor!.SpecialtyId == specialtyId.Value);
        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);
        if (channel.HasValue)
            query = query.Where(a => a.Channel == channel.Value);
        if (fromDate.HasValue)
        {
            var fromUtc = _clock.FromVnTime(fromDate.Value.ToDateTime(TimeOnly.MinValue));
            query = query.Where(a => a.TimeSlot!.StartAt >= fromUtc);
        }
        if (toDate.HasValue)
        {
            var toUtc = _clock.FromVnTime(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
            query = query.Where(a => a.TimeSlot!.StartAt < toUtc);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Appointment> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<IReadOnlyList<Appointment>> GetUpcomingConfirmedForReminderAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        => await _db.Appointments.AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.TimeSlot).ThenInclude(s => s!.Doctor)
            .Where(a => a.Status == AppointmentStatus.CONFIRMED &&
                        a.DoctorAbsenceFlaggedAt == null && // bác sĩ nghỉ: người bệnh đã nhận tin riêng, không nhắc đi khám
                        a.TimeSlot!.StartAt >= fromUtc && a.TimeSlot.StartAt <= toUtc &&
                        !_db.OutboxMessages.Any(o => o.Type == OutboxType.SMS && o.AggregateId == a.Id && o.Payload.Contains("REMINDER")))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Appointment>> GetHeldByUserAsync(string userId, Channel channel, CancellationToken ct = default)
        => await _db.Appointments.AsNoTracking()
            .Where(a => a.CreatedByUserId == userId && a.Channel == channel && a.Status == AppointmentStatus.SLOT_HELD)
            .OrderBy(a => a.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Appointment>> GetActiveByScheduleAsync(int workScheduleId, DateTime fromUtc, CancellationToken ct = default)
        => await _db.Appointments
            .Include(a => a.Patient)
            .Include(a => a.TimeSlot)
            .Where(a => a.TimeSlot!.WorkScheduleId == workScheduleId &&
                        (a.Status == AppointmentStatus.CONFIRMED || a.Status == AppointmentStatus.SLOT_HELD) &&
                        a.TimeSlot.StartAt >= fromUtc)
            .OrderBy(a => a.TimeSlot!.StartAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Appointment>> GetConfirmedByDoctorRangeAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        => await _db.Appointments
            .Include(a => a.Patient)
            .Include(a => a.TimeSlot).ThenInclude(s => s!.Room)
            .Where(a => a.TimeSlot!.DoctorId == doctorId &&
                        (a.Status == AppointmentStatus.CONFIRMED || a.Status == AppointmentStatus.SLOT_HELD) &&
                        a.TimeSlot.StartAt >= fromUtc && a.TimeSlot.StartAt < toUtc)
            .ToListAsync(ct);
}
