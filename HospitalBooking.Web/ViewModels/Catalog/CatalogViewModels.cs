using HospitalBooking.Web.Models.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HospitalBooking.Web.ViewModels.Catalog;

public class SpecialtyCardVM
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal ConsultationFee { get; set; }
    public int ActiveDoctorCount { get; set; }
}

public class HomeIndexVM
{
    public string? Search { get; set; }
    public IReadOnlyList<SpecialtyCardVM> FeaturedSpecialties { get; set; } = Array.Empty<SpecialtyCardVM>();
}

public class PublicSpecialtiesVM
{
    public string? Search { get; set; }
    public IReadOnlyList<SpecialtyCardVM> Specialties { get; set; } = Array.Empty<SpecialtyCardVM>();
}

public class DoctorCardVM
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public int SpecialtyId { get; set; }
    public string SpecialtyName { get; set; } = string.Empty;
    public decimal ConsultationFee { get; set; }
    public int AvailableSlots7Days { get; set; }
}

public class PublicDoctorsVM
{
    public int? SpecialtyId { get; set; }
    public string? Search { get; set; }
    public List<SelectListItem> Specialties { get; set; } = new();
    public IReadOnlyList<DoctorCardVM> Doctors { get; set; } = Array.Empty<DoctorCardVM>();
}

public class DayTabVM
{
    public DateOnly Date { get; set; }
    public bool HasSchedule { get; set; }
    public bool IsSelected { get; set; }
}

public class PublicSlotItemVM
{
    public int Id { get; set; }
    public DateTime StartVn { get; set; }
    public DateTime EndVn { get; set; }
    public string RoomCode { get; set; } = string.Empty;
    public SlotStatus Status { get; set; }
    public SlotQuota Quota { get; set; }
    public bool IsPast { get; set; }

    public bool IsSelectable => Status == SlotStatus.AVAILABLE && Quota == SlotQuota.ONLINE && !IsPast;

    public string StatusNote => (Status, Quota, IsPast) switch
    {
        (_, _, true) => "Đã qua giờ",
        (SlotStatus.BOOKED, _, _) => "Đã có người đặt",
        (SlotStatus.HELD, _, _) => "Đang được giữ",
        (SlotStatus.BLOCKED, _, _) => "Tạm ngưng",
        (SlotStatus.AVAILABLE, SlotQuota.SHARED, _) => "Đặt tại quầy",
        _ => "Trống"
    };
}

public class PublicSlotsVM
{
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public int SpecialtyId { get; set; }
    public string SpecialtyName { get; set; } = string.Empty;
    public decimal ConsultationFee { get; set; }
    public string? RoomDisplay { get; set; }
    public DateOnly SelectedDate { get; set; }
    public IReadOnlyList<DayTabVM> Days { get; set; } = Array.Empty<DayTabVM>();
    public IReadOnlyList<PublicSlotItemVM> Slots { get; set; } = Array.Empty<PublicSlotItemVM>();
}
