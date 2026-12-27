namespace HospitalBooking.Web.Models.Interfaces;

public interface IClock
{
    DateTime UtcNow { get; }
    DateTime VnNow => UtcNow.AddHours(7);
    DateOnly VnToday => DateOnly.FromDateTime(VnNow);
    DateTime ToVnTime(DateTime utcDateTime) => DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc).AddHours(7);
    DateTime FromVnTime(DateTime vnDateTime) => DateTime.SpecifyKind(vnDateTime.AddHours(-7), DateTimeKind.Utc);
}
