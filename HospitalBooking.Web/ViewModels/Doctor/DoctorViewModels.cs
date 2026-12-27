using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.ViewModels.Doctor;

public class DoctorScheduleSlotVM
{
    public DateTime StartVn { get; set; }
    public DateTime EndVn { get; set; }
    public string RoomCode { get; set; } = string.Empty;
    public SlotStatus SlotStatus { get; set; }
    public SlotQuota Quota { get; set; }
    public string? AppointmentCode { get; set; }
    public AppointmentStatus? AppointmentStatus { get; set; }
    public string? PatientName { get; set; }
    public int? PatientBirthYear { get; set; }
    public string? HisPatientCode { get; set; }
    public string? Reason { get; set; }
}

public class DoctorScheduleVM
{
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public DateOnly SelectedDate { get; set; }
    public bool WeekView { get; set; }
    public IReadOnlyList<DoctorScheduleSlotVM> Slots { get; set; } = Array.Empty<DoctorScheduleSlotVM>();
}

public class DoctorAbsenceVM
{
    public string DoctorName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn từ ngày.")]
    [Display(Name = "Từ ngày")]
    public DateOnly FromDate { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn đến ngày.")]
    [Display(Name = "Đến ngày")]
    public DateOnly ToDate { get; set; }

    [StringLength(300)]
    [Display(Name = "Lý do nghỉ")]
    public string? Reason { get; set; }

    public bool AutoCancelAndRefund { get; set; } = true;
}
