using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Interfaces;

public interface INotificationSender
{
    Task<bool> SendAsync(OutboxType type, string payload, CancellationToken ct = default);
}
