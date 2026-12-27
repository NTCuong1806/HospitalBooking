using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.ViewModels.Staff;

public class StaffPatientItemVM
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public string Phone { get; set; } = string.Empty;
    public string? InsuranceNo { get; set; }
    public string? HisPatientCode { get; set; }
}

public class StaffPatientIndexVM
{
    public string? Search { get; set; }
    public PagedResult<StaffPatientItemVM> Paged { get; set; } = new();
}

public class StaffPatientFormVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
    [StringLength(100)]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn ngày sinh.")]
    [Display(Name = "Ngày sinh")]
    public DateOnly DateOfBirth { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddYears(-25));

    [Required]
    [Display(Name = "Giới tính")]
    public Gender Gender { get; set; } = Gender.M;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [RegularExpression(@"^0\d{9}$", ErrorMessage = "Số điện thoại phải gồm 10 chữ số, bắt đầu bằng số 0.")]
    [Display(Name = "Số điện thoại")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Email không đúng định dạng.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [RegularExpression(@"^(\d{9}|\d{12})?$", ErrorMessage = "CCCD phải gồm 9 hoặc 12 chữ số.")]
    [Display(Name = "CCCD")]
    public string? NationalId { get; set; }

    public string? MaskedNationalId { get; set; }

    [Display(Name = "Số thẻ BHYT")]
    public string? InsuranceNo { get; set; }

    [StringLength(30, ErrorMessage = "Mã hồ sơ HIS tối đa 30 ký tự.")]
    [Display(Name = "Mã hồ sơ bệnh án (HIS)")]
    public string? HisPatientCode { get; set; }
}

public class StaffAppointmentItemVM
{
    public string Code { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
    public AppointmentStatus Status { get; set; }
    public Channel Channel { get; set; }
    public string PaymentSummary { get; set; } = "Chưa TT";
    public bool DoctorAbsenceFlagged { get; set; }
}

public class StaffAppointmentIndexVM
{
    public string? Search { get; set; }
    public int? DoctorId { get; set; }
    public int? SpecialtyId { get; set; }
    public AppointmentStatus? Status { get; set; }
    public Channel? Channel { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public List<SelectListItem> Doctors { get; set; } = new();
    public List<SelectListItem> Specialties { get; set; } = new();
    public PagedResult<StaffAppointmentItemVM> Paged { get; set; } = new();
}

public class StaffBookingVM
{
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;
    public int? SpecialtyId { get; set; }
    public int? DoctorId { get; set; }
    public DateOnly Date { get; set; }
    public List<SelectListItem> Specialties { get; set; } = new();
    public List<SelectListItem> Doctors { get; set; } = new();
    public IReadOnlyList<(int SlotId, DateTime StartVn, string RoomCode, SlotQuota Quota, SlotStatus Status)> Slots { get; set; }
        = Array.Empty<(int, DateTime, string, SlotQuota, SlotStatus)>();
}
