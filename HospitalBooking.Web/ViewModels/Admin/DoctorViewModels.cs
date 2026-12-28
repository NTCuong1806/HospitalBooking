using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Common;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.ViewModels.Admin;

public class DoctorItemVM
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string SpecialtyName { get; set; } = string.Empty;
    public string? HisDoctorCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? AccountEmail { get; set; }
    public bool IsActive { get; set; }
}

public class DoctorIndexVM
{
    public string? Search { get; set; }
    public int? SpecialtyId { get; set; }
    public bool? IsActive { get; set; }
    public List<SelectListItem> Specialties { get; set; } = new();
    public PagedResult<DoctorItemVM> Paged { get; set; } = new();
}

public class DoctorFormVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn chuyên khoa.")]
    [Display(Name = "Chuyên khoa")]
    public int SpecialtyId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập họ tên bác sĩ.")]
    [StringLength(100, ErrorMessage = "Họ tên tối đa 100 ký tự.")]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "Chức danh tối đa 50 ký tự.")]
    [Display(Name = "Chức danh")]
    public string? Title { get; set; }

    [StringLength(20)]
    [Display(Name = "Số điện thoại")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "Email không đúng định dạng.")]
    [StringLength(150)]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [StringLength(30)]
    [Display(Name = "Mã bác sĩ HIS")]
    public string? HisDoctorCode { get; set; }

    [Display(Name = "Tài khoản đăng nhập")]
    public string? UserId { get; set; }

    [Display(Name = "Đang hoạt động")]
    public bool IsActive { get; set; } = true;

    public List<SelectListItem> Specialties { get; set; } = new();
    public List<SelectListItem> Accounts { get; set; } = new();
}
