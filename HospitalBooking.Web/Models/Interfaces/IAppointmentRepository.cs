using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Interfaces;

public interface IAppointmentRepository
{
    Task<Appointment?> GetByCodeAsync(string code, bool includeDetails = true, CancellationToken ct = default);
    Task<Appointment?> GetByIdAsync(int id, bool includeDetails = true, CancellationToken ct = default);
    Task<bool> HasOverlappingActiveAppointmentAsync(int patientId, DateTime startAtUtc, DateTime endAtUtc, int? excludeAppointmentId = null, CancellationToken ct = default);
    Task<string> GenerateUniqueCodeAsync(DateOnly dateVn, CancellationToken ct = default);
    Task AddAsync(Appointment appointment, CancellationToken ct = default);
    Task<bool> TryUpdateConfirmedWithRowVersionAsync(int id, byte[] rowVersion, AppointmentStatus newStatus, CancelSource? cancelSource, DateTime? cancelledAt, string? cancelReason, CancellationToken ct = default);
    Task<int> ExpireHeldAppointmentsAsync(DateTime nowUtc, CancellationToken ct = default);
    Task<PagedResult<Appointment>> GetPagedByPatientAsync(int patientId, AppointmentStatus? status, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default);
    Task<PagedResult<Appointment>> GetPagedForStaffAsync(string? search, int? doctorId, int? specialtyId, AppointmentStatus? status, Channel? channel, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> GetUpcomingConfirmedForReminderAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    /// <summary>Lịch hẹn còn hiệu lực (SLOT_HELD, CONFIRMED) của một ca làm việc, tính từ thời điểm cho trước.</summary>
    Task<IReadOnlyList<Appointment>> GetHeldByUserAsync(string userId, Channel channel, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> GetActiveByScheduleAsync(int workScheduleId, DateTime fromUtc, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> GetConfirmedByDoctorRangeAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}
