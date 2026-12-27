using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Interfaces;

public interface IPaymentRepository
{
    Task<Payment?> GetByOrderCodeAsync(string orderCode, bool includeAppointment = true, CancellationToken ct = default);
    Task<Payment?> GetByProviderTxnIdAsync(string providerTxnId, CancellationToken ct = default);
    Task<Payment?> GetLatestSuccessByAppointmentIdAsync(int appointmentId, CancellationToken ct = default);
    Task<IReadOnlyList<Payment>> GetPendingOlderThanAsync(DateTime cutoffUtc, CancellationToken ct = default);
    Task<IReadOnlyList<Payment>> GetByPatientIdAsync(int patientId, CancellationToken ct = default);
    Task AddAsync(Payment payment, CancellationToken ct = default);
}
