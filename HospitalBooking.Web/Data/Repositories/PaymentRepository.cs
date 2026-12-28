using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class PaymentRepository : IPaymentRepository
{
    private readonly BookingDbContext _db;

    public PaymentRepository(BookingDbContext db) => _db = db;

    public Task<Payment?> GetByOrderCodeAsync(string orderCode, bool includeAppointment = true, CancellationToken ct = default)
    {
        var query = _db.Payments.AsQueryable();
        if (includeAppointment)
        {
            query = query
                .Include(p => p.Appointment).ThenInclude(a => a!.Patient)
                .Include(p => p.Appointment).ThenInclude(a => a!.TimeSlot).ThenInclude(s => s!.Doctor).ThenInclude(d => d!.Specialty)
                .Include(p => p.Appointment).ThenInclude(a => a!.TimeSlot).ThenInclude(s => s!.Room);
        }
        return query.FirstOrDefaultAsync(p => p.OrderCode == orderCode, ct);
    }

    public Task<Payment?> GetByProviderTxnIdAsync(string providerTxnId, CancellationToken ct = default)
        => _db.Payments.FirstOrDefaultAsync(p => p.ProviderTxnId == providerTxnId, ct);

    public Task<Payment?> GetLatestSuccessByAppointmentIdAsync(int appointmentId, CancellationToken ct = default)
        => _db.Payments
            .Where(p => p.AppointmentId == appointmentId &&
                        (p.Status == PaymentStatus.SUCCESS || p.Status == PaymentStatus.PARTIALLY_REFUNDED || p.Status == PaymentStatus.REFUNDED))
            .OrderByDescending(p => p.PaidAt)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Payment>> GetPendingOlderThanAsync(DateTime cutoffUtc, CancellationToken ct = default)
        => await _db.Payments
            .Where(p => p.Status == PaymentStatus.PENDING && p.CreatedAt <= cutoffUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Payment>> GetByPatientIdAsync(int patientId, CancellationToken ct = default)
        => await _db.Payments.AsNoTracking()
            .Include(p => p.Appointment)
            .Where(p => p.Appointment!.PatientId == patientId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    public async Task<bool> TryClaimPendingAsync(int paymentId, string rawCallback, CancellationToken ct = default)
        => await _db.Payments
            .Where(p => p.Id == paymentId && p.Status == PaymentStatus.PENDING)
            .ExecuteUpdateAsync(x => x.SetProperty(p => p.RawCallback, rawCallback), ct) == 1;

    public Task AddAsync(Payment payment, CancellationToken ct = default)
    {
        _db.Payments.Add(payment);
        return Task.CompletedTask;
    }
}
