using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Models.Services;

public class SlotService
{
    private readonly ISlotRepository _slots;
    private readonly IAppointmentRepository _appointments;
    private readonly IAuditLog _audit;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;
    private readonly BookingOptions _bookingOptions;

    public SlotService(
        ISlotRepository slots,
        IAppointmentRepository appointments,
        IAuditLog audit,
        IUnitOfWork uow,
        IClock clock,
        IOptions<BookingOptions> bookingOptions)
    {
        _slots = slots;
        _appointments = appointments;
        _audit = audit;
        _uow = uow;
        _clock = clock;
        _bookingOptions = bookingOptions.Value;
    }

    public async Task<(bool Success, DateTime HeldUntilUtc)> TryHoldAsync(int slotId, string userId, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var heldUntil = now.AddMinutes(_bookingOptions.HoldMinutes);
        var ok = await _slots.TryHoldAsync(slotId, userId, now, heldUntil, ct);
        return (ok, heldUntil);
    }

    public async Task<bool> ReleaseHoldAsync(int slotId, string? expectedUserId = null, string? actorUserId = null, CancellationToken ct = default)
    {
        var released = await _slots.ReleaseHeldSlotAsync(slotId, expectedUserId, ct);
        if (released)
        {
            await _audit.LogAsync(actorUserId ?? expectedUserId, "SLOT_RELEASED", nameof(TimeSlot), slotId.ToString(), null, ct);
            await _uow.SaveChangesAsync(ct);
        }
        return released;
    }

    public Task<IReadOnlyList<TimeSlot>> GetDoctorScheduleWithAppointmentsAsync(int doctorId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var fromUtc = _clock.FromVnTime(fromDate.ToDateTime(TimeOnly.MinValue));
        var toUtc = _clock.FromVnTime(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue));
        return _slots.GetSlotsForDoctorRangeAsync(doctorId, fromUtc, toUtc, ct);
    }

    public async Task<int> ReleaseExpiredHoldsAsync(CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        await using var tx = await _uow.BeginTransactionAsync(ct);
        var expiredAppts = await _appointments.ExpireHeldAppointmentsAsync(now, ct);
        var releasedSlots = await _slots.ReleaseExpiredSlotsAsync(now, ct);
        if (expiredAppts > 0 || releasedSlots > 0)
        {
            await _audit.LogAsync(null, "HOLD_EXPIRED_BATCH", nameof(TimeSlot), null, $"ExpiredAppts={expiredAppts};ReleasedSlots={releasedSlots}", ct);
            await _uow.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return releasedSlots;
    }
}
