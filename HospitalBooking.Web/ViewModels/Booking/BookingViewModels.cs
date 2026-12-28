using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.ViewModels.Booking;

public class BookingHoldVM
{
    public string Code { get; set; } = string.Empty;
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
    public decimal ConsultationFee { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;
    public DateTime HoldExpiresAtUtc { get; set; }
    public DateTime ServerNowUtc { get; set; }

    [StringLength(500, ErrorMessage = "Lý do khám tối đa 500 ký tự.")]
    [Display(Name = "Lý do khám")]
    public string? Reason { get; set; }
}

public class AppointmentItemVM
{
    public string Code { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
    public AppointmentStatus Status { get; set; }
    public Channel Channel { get; set; }
    public decimal Fee { get; set; }
}

public class AppointmentIndexVM
{
    public AppointmentStatus? Status { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public PagedResult<AppointmentItemVM> Paged { get; set; } = new();
}

public class AppointmentDetailsVM
{
    public string Code { get; set; } = string.Empty;
    public AppointmentStatus Status { get; set; }
    public Channel Channel { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
    public DateTime EndVn { get; set; }
    public decimal Fee { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? CancelReason { get; set; }
    public int RescheduleCount { get; set; }
    public int MaxReschedules { get; set; }
    public DateTime? HoldExpiresAtUtc { get; set; }
    public bool DoctorAbsenceFlagged { get; set; }
    public string? HisPatientCode { get; set; }
    public string? CancelRefundMessage { get; set; }
    public bool CanPay { get; set; }
    public bool CanCancel { get; set; }
    public string? CancelBlockReason { get; set; }
    public bool CanReschedule { get; set; }
    public string? RescheduleBlockReason { get; set; }

    public IReadOnlyList<(string OrderCode, decimal Amount, PaymentStatus Status, DateTime CreatedVn)> Payments { get; set; }
        = Array.Empty<(string, decimal, PaymentStatus, DateTime)>();
    public IReadOnlyList<(decimal Amount, int Percent, RefundReason Reason, RefundStatus Status, DateTime CreatedVn)> Refunds { get; set; }
        = Array.Empty<(decimal, int, RefundReason, RefundStatus, DateTime)>();
}

public class CancelAppointmentVM
{
    public string Code { get; set; } = string.Empty;
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
    public bool Allowed { get; set; }
    public int RefundPercent { get; set; }
    public decimal RefundAmount { get; set; }
    public string PolicyMessage { get; set; } = string.Empty;

    [StringLength(300, ErrorMessage = "Lý do hủy tối đa 300 ký tự.")]
    [Display(Name = "Lý do hủy")]
    public string? CancelReason { get; set; }
}

public class RescheduleSlotOptionVM
{
    public int SlotId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string RoomCode { get; set; } = string.Empty;
    public DateTime StartVn { get; set; }
}

public class RescheduleAppointmentVM
{
    public string Code { get; set; } = string.Empty;
    public string CurrentDoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public DateTime CurrentStartVn { get; set; }
    public int RescheduleCount { get; set; }
    public int MaxReschedules { get; set; }
    public bool Eligible { get; set; }
    public string? IneligibleReason { get; set; }

    public DateOnly SelectedDate { get; set; }
    public int? FilterDoctorId { get; set; }
    public List<SelectListItem> Doctors { get; set; } = new();
    public IReadOnlyList<RescheduleSlotOptionVM> AvailableSlots { get; set; } = Array.Empty<RescheduleSlotOptionVM>();
}

public class PatientProfileVM
{
    /// <summary>Chỉ hiển thị; nhân viên tiếp nhận là người liên kết mã hồ sơ.</summary>
    [BindNever]
    public string? HisPatientCode { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
    [StringLength(100)]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn ngày sinh.")]
    [Display(Name = "Ngày sinh")]
    public DateOnly? DateOfBirth { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn giới tính.")]
    [Display(Name = "Giới tính")]
    public Gender? Gender { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [RegularExpression(@"^0\d{9}$", ErrorMessage = "Số điện thoại phải gồm 10 chữ số, bắt đầu bằng số 0.")]
    [Display(Name = "Số điện thoại")]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Email không đúng định dạng.")]
    [StringLength(150)]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [StringLength(12)]
    [RegularExpression(@"^(\d{9}|\d{12})?$", ErrorMessage = "CCCD phải gồm 9 hoặc 12 chữ số.")]
    [Display(Name = "Số CCCD (nhập mới nếu muốn thay đổi)")]
    public string? NationalId { get; set; }

    public string? MaskedNationalId { get; set; }

    [StringLength(20)]
    [Display(Name = "Số thẻ BHYT")]
    public string? InsuranceNo { get; set; }
}
