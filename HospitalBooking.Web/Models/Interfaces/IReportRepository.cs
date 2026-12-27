namespace HospitalBooking.Web.Models.Interfaces;

public record DashboardSummaryDto(
    int TotalAppointments,
    int ConfirmedAppointments,
    decimal NetRevenue,
    int PendingOrFailedRefunds);

public record DailyCountDto(DateOnly Date, int Count);
public record SpecialtyCountDto(string SpecialtyName, int Count);
public record StatusCountDto(string Status, int Count);
public record DoctorFillRateDto(string DoctorName, string SpecialtyName, int TotalSlots, int BookedSlots);

public interface IReportRepository
{
    Task<DashboardSummaryDto> GetSummaryAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<IReadOnlyList<DailyCountDto>> GetAppointmentsByDayAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<IReadOnlyList<SpecialtyCountDto>> GetAppointmentsBySpecialtyAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<IReadOnlyList<StatusCountDto>> GetAppointmentsByStatusAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<IReadOnlyList<DoctorFillRateDto>> GetDoctorFillRatesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}
