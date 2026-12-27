using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.ViewModels.Admin;

public class WorkScheduleItemVM
{
    public int Id { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SlotMinutes { get; set; }
    public WorkScheduleStatus Status { get; set; }
    public int SlotCount { get; set; }
}

public class WorkScheduleIndexVM
{
    public int? DoctorId { get; set; }
    public int? RoomId { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public List<SelectListItem> Doctors { get; set; } = new();
    public List<SelectListItem> Rooms { get; set; } = new();
    public PagedResult<WorkScheduleItemVM> Paged { get; set; } = new();
}

public class CancelWorkScheduleVM
{
    public int Id { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int AffectedAppointments { get; set; }

    [Display(Name = "Lý do hủy ca")]
    public string? Reason { get; set; }

    public bool AutoCancelAndRefund { get; set; } = true;
}

public class WorkScheduleFormVM
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn bác sĩ.")]
    [Display(Name = "Bác sĩ")]
    public int DoctorId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn phòng khám.")]
    [Display(Name = "Phòng khám")]
    public int RoomId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn ngày làm việc.")]
    [Display(Name = "Ngày làm việc")]
    public DateOnly WorkDate { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập giờ bắt đầu.")]
    [Display(Name = "Giờ bắt đầu")]
    public TimeOnly StartTime { get; set; } = new(7, 30);

    [Required(ErrorMessage = "Vui lòng nhập giờ kết thúc.")]
    [Display(Name = "Giờ kết thúc")]
    public TimeOnly EndTime { get; set; } = new(11, 30);

    [Required(ErrorMessage = "Vui lòng nhập số phút mỗi khung.")]
    [Range(10, 60, ErrorMessage = "Thời lượng mỗi khung từ 10 đến 60 phút.")]
    [Display(Name = "Số phút / khung")]
    public int SlotMinutes { get; set; } = 20;

    [Display(Name = "Sinh khung giờ ngay sau khi lưu")]
    public bool GenerateSlotsNow { get; set; } = true;

    public List<SelectListItem> Doctors { get; set; } = new();
    public List<SelectListItem> Rooms { get; set; } = new();
}

public class SlotItemVM
{
    public int Id { get; set; }
    public DateTime StartVn { get; set; }
    public DateTime EndVn { get; set; }
    public SlotStatus Status { get; set; }
    public SlotQuota Quota { get; set; }
}

public class ScheduleSlotsVM
{
    public int ScheduleId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public WorkScheduleStatus ScheduleStatus { get; set; }
    public IReadOnlyList<SlotItemVM> Slots { get; set; } = Array.Empty<SlotItemVM>();
}
