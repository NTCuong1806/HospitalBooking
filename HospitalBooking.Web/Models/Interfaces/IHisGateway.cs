namespace HospitalBooking.Web.Models.Interfaces;

public record HisSyncResult(bool Succeeded, string? ErrorMessage = null);

public interface IHisGateway
{
    Task<HisSyncResult> SyncAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default);
    Task<HisSyncResult> CancelAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default);
}
