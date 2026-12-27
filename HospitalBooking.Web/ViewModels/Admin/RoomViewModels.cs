using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Common;

namespace HospitalBooking.Web.ViewModels.Admin;

public class RoomItemVM
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public bool IsActive { get; set; }
}

public class RoomIndexVM
{
    public string? Search { get; set; }
    public bool? IsActive { get; set; }
    public PagedResult<RoomItemVM> Paged { get; set; } = new();
}

public class RoomFormVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã phòng.")]
    [StringLength(20, ErrorMessage = "Mã phòng tối đa 20 ký tự.")]
    [Display(Name = "Mã phòng")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên phòng.")]
    [StringLength(100, ErrorMessage = "Tên phòng tối đa 100 ký tự.")]
    [Display(Name = "Tên phòng")]
    public string Name { get; set; } = string.Empty;

    [StringLength(200, ErrorMessage = "Vị trí tối đa 200 ký tự.")]
    [Display(Name = "Vị trí (tòa/tầng)")]
    public string? Location { get; set; }

    [Display(Name = "Đang hoạt động")]
    public bool IsActive { get; set; } = true;
}
