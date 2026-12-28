using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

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
    [BindNever]
    public string DoctorName { get; set; } = string.Empty;

    /// <summary>True: nghỉ một ca (<see cref="WorkScheduleId"/>). False: nghỉ theo khoảng ngày.</summary>
    public bool ByShift { get; set; }

    [Display(Name = "Ca làm việc")]
    public int? WorkScheduleId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn từ ngày.")]
    [Display(Name = "Từ ngày")]
    public DateOnly FromDate { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn đến ngày.")]
    [Display(Name = "Đến ngày")]
    public DateOnly ToDate { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập lý do nghỉ.")]
    [StringLength(300)]
    [Display(Name = "Lý do nghỉ")]
    public string? Reason { get; set; }

    public bool AutoCancelAndRefund { get; set; } = true;

    [BindNever]
    public List<SelectListItem> Shifts { get; set; } = new();

    /// <summary>Có giá trị khi đang ở bước xem trước.</summary>
    [BindNever]
    public AbsencePreviewVM? Preview { get; set; }
}

public record AbsencePreviewVM(int SlotsToBlock, int AffectedAppointments);
