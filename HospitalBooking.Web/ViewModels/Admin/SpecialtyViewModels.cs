using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Common;

namespace HospitalBooking.Web.ViewModels.Admin;

public class SpecialtyItemVM
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal ConsultationFee { get; set; }
    public bool IsActive { get; set; }
    public int DoctorCount { get; set; }
}

public class SpecialtyIndexVM
{
    public string? Search { get; set; }
    public bool? IsActive { get; set; }
    public PagedResult<SpecialtyItemVM> Paged { get; set; } = new();
}

public class SpecialtyFormVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên chuyên khoa.")]
    [StringLength(100, ErrorMessage = "Tên chuyên khoa tối đa 100 ký tự.")]
    [Display(Name = "Tên chuyên khoa")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Mô tả tối đa 500 ký tự.")]
    [Display(Name = "Mô tả")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập phí khám.")]
    [Range(0, 50000000, ErrorMessage = "Phí khám phải lớn hơn hoặc bằng 0.")]
    [Display(Name = "Phí khám (VNĐ)")]
    public decimal ConsultationFee { get; set; } = 200000;

    [Display(Name = "Đang hoạt động")]
    public bool IsActive { get; set; } = true;
}
