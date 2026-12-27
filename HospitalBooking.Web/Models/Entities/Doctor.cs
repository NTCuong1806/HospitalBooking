namespace HospitalBooking.Web.Models.Entities;

public class Doctor
{
    public int Id { get; set; }
    public int SpecialtyId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? HisDoctorCode { get; set; }
    public string? UserId { get; set; }
    public bool IsActive { get; set; } = true;

    public Specialty? Specialty { get; set; }
    public AppUser? User { get; set; }
    public ICollection<WorkSchedule> WorkSchedules { get; set; } = new List<WorkSchedule>();
    public ICollection<TimeSlot> TimeSlots { get; set; } = new List<TimeSlot>();
}
