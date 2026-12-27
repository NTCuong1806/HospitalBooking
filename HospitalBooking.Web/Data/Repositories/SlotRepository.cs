using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class SlotRepository : ISlotRepository
{
    private readonly BookingDbContext _db;

    public SlotRepository(BookingDbContext db) => _db = db;

    public async Task<bool> TryHoldAsync(int slotId, string userId, DateTime nowUtc, DateTime heldUntilUtc, CancellationToken ct = default)
    {
        var rows = await _db.TimeSlots
            .Where(s => s.Id == slotId &&
                        (s.Status == SlotStatus.AVAILABLE ||
                         (s.Status == SlotStatus.HELD && s.HeldUntil <= nowUtc))) // giữ chỗ đã quá hạn thì giữ lại được (U04)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, SlotStatus.HELD)
                .SetProperty(s => s.HeldByUserId, userId)
                .SetProperty(s => s.HeldUntil, heldUntilUtc), ct);

        return rows == 1;
    }

    public async Task<bool> ReleaseHeldSlotAsync(int slotId, string? expectedHeldByUserId = null, CancellationToken ct = default)
    {
        var query = _db.TimeSlots.Where(s => s.Id == slotId && s.Status == SlotStatus.HELD);
        if (!string.IsNullOrEmpty(expectedHeldByUserId))
            query = query.Where(s => s.HeldByUserId == expectedHeldByUserId);

        var rows = await query.ExecuteUpdateAsync(set => set
            .SetProperty(s => s.Status, SlotStatus.AVAILABLE)
            .SetProperty(s => s.HeldByUserId, (string?)null)
            .SetProperty(s => s.HeldUntil, (DateTime?)null), ct);

        return rows == 1;
    }

    public async Task<bool> ReleaseBookedSlotAsync(int slotId, CancellationToken ct = default)
    {
        var rows = await _db.TimeSlots
            .Where(s => s.Id == slotId && s.Status == SlotStatus.BOOKED)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, SlotStatus.AVAILABLE)
                .SetProperty(s => s.HeldByUserId, (string?)null)
                .SetProperty(s => s.HeldUntil, (DateTime?)null), ct);

        return rows == 1;
    }

    public async Task<bool> MarkSlotBookedAsync(int slotId, string userId, DateTime nowUtc, CancellationToken ct = default)
    {
        var rows = await _db.TimeSlots
            .Where(s => s.Id == slotId && s.Status == SlotStatus.HELD && s.HeldByUserId == userId && s.HeldUntil > nowUtc)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, SlotStatus.BOOKED)
                .SetProperty(s => s.HeldByUserId, (string?)null)
                .SetProperty(s => s.HeldUntil, (DateTime?)null), ct);

        return rows == 1;
    }

    public async Task<bool> TryBookLatePaymentSlotAsync(int slotId, string userId, DateTime nowUtc, CancellationToken ct = default)
    {
        var rows = await _db.TimeSlots
            .Where(s => s.Id == slotId &&
                        (s.Status == SlotStatus.AVAILABLE ||
                         (s.Status == SlotStatus.HELD && (s.HeldByUserId == userId || s.HeldUntil <= nowUtc))))
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, SlotStatus.BOOKED)
                .SetProperty(s => s.HeldByUserId, (string?)null)
                .SetProperty(s => s.HeldUntil, (DateTime?)null), ct);

        return rows == 1;
    }

    public Task<int> ReleaseExpiredSlotsAsync(DateTime nowUtc, CancellationToken ct = default)
        => _db.TimeSlots
            .Where(s => s.Status == SlotStatus.HELD && s.HeldUntil <= nowUtc)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Status, SlotStatus.AVAILABLE)
                .SetProperty(s => s.HeldByUserId, (string?)null)
                .SetProperty(s => s.HeldUntil, (DateTime?)null), ct);

    public Task<TimeSlot?> GetByIdWithDetailsAsync(int slotId, CancellationToken ct = default)
        => _db.TimeSlots
            .Include(s => s.Doctor).ThenInclude(d => d!.Specialty)
            .Include(s => s.Room)
            .FirstOrDefaultAsync(s => s.Id == slotId, ct);

    public async Task<IReadOnlyList<TimeSlot>> GetSlotsForDoctorRangeAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        => await _db.TimeSlots
            .Include(s => s.Room)
            .Include(s => s.Appointments.Where(a => a.Status == AppointmentStatus.SLOT_HELD || a.Status == AppointmentStatus.CONFIRMED))
                .ThenInclude(a => a.Patient)
            .Where(s => s.DoctorId == doctorId && s.StartAt >= fromUtc && s.StartAt < toUtc)
            .OrderBy(s => s.StartAt)
            .ToListAsync(ct);
}
