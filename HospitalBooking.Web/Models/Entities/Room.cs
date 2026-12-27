namespace HospitalBooking.Web.Models.Entities;

public class Room
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<WorkSchedule> WorkSchedules { get; set; } = new List<WorkSchedule>();
    public ICollection<TimeSlot> TimeSlots { get; set; } = new List<TimeSlot>();
}
