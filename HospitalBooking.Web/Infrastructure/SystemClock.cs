using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Infrastructure;

public class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
