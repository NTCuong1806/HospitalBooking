using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Entities;

public class Patient
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? NationalIdEncrypted { get; set; }
    public string? InsuranceNo { get; set; }
    public string? HisPatientCode { get; set; }

    /// <summary>False với hồ sơ vừa sinh ra khi đăng ký, cho tới khi người bệnh hoặc nhân viên nhập ngày sinh và giới tính thật.</summary>
    public bool IsProfileComplete { get; set; } = true;

    public AppUser? User { get; set; }
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
