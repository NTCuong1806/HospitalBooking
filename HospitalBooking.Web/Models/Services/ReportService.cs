using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

public class ReportService
{
    private readonly IReportRepository _reports;
    private readonly IClock _clock;

    public ReportService(IReportRepository reports, IClock clock)
    {
        _reports = reports;
        _clock = clock;
    }

    public async Task<(DashboardSummaryDto Summary, IReadOnlyList<DailyCountDto> ByDay, IReadOnlyList<SpecialtyCountDto> BySpecialty, IReadOnlyList<StatusCountDto> ByStatus, IReadOnlyList<DoctorFillRateDto> FillRates)>
        GetDashboardAsync(DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var fromUtc = _clock.FromVnTime(fromDate.ToDateTime(TimeOnly.MinValue));
        var toUtc = _clock.FromVnTime(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var summary = await _reports.GetSummaryAsync(fromUtc, toUtc, ct);
        var byDay = await _reports.GetAppointmentsByDayAsync(fromUtc, toUtc, ct);
        var bySpec = await _reports.GetAppointmentsBySpecialtyAsync(fromUtc, toUtc, ct);
        var byStatus = await _reports.GetAppointmentsByStatusAsync(fromUtc, toUtc, ct);
        var fillRates = await _reports.GetDoctorFillRatesAsync(fromUtc, toUtc, ct);

        return (summary, byDay, bySpec, byStatus, fillRates);
    }
}
