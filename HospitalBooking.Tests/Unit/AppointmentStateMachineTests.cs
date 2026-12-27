using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>Ma trận chuyển trạng thái của lịch hẹn và khung giờ: mọi cặp được kiểm tra với tập cho phép theo đặc tả.</summary>
public class AppointmentStateMachineTests
{
    private static readonly HashSet<(AppointmentStatus, AppointmentStatus)> AllowedAppointment = new()
    {
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.CONFIRMED),
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.EXPIRED),
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.FAILED),
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.CANCELLED),
        (AppointmentStatus.CONFIRMED, AppointmentStatus.CANCELLED),
        (AppointmentStatus.EXPIRED, AppointmentStatus.CONFIRMED), // thanh toán muộn (I05)
    };

    private static readonly HashSet<(SlotStatus, SlotStatus)> AllowedSlot = new()
    {
        (SlotStatus.AVAILABLE, SlotStatus.HELD),
        (SlotStatus.HELD, SlotStatus.BOOKED),
        (SlotStatus.HELD, SlotStatus.AVAILABLE),
        (SlotStatus.BOOKED, SlotStatus.AVAILABLE),
        (SlotStatus.AVAILABLE, SlotStatus.BLOCKED),
        (SlotStatus.HELD, SlotStatus.BLOCKED),
        (SlotStatus.BOOKED, SlotStatus.BLOCKED),
        (SlotStatus.BLOCKED, SlotStatus.AVAILABLE),
    };

    [Fact]
    public void Ma_tran_lich_hen_chi_cho_phep_dung_cac_chuyen_doi_trong_dac_ta()
    {
        foreach (AppointmentStatus from in Enum.GetValues<AppointmentStatus>())
            foreach (AppointmentStatus to in Enum.GetValues<AppointmentStatus>())
                Assert.True(AllowedAppointment.Contains((from, to)) == AppointmentStateMachine.CanTransition(from, to),
                    $"Lịch hẹn {from} → {to}: kỳ vọng {AllowedAppointment.Contains((from, to))}");
    }

    [Fact]
    public void Ma_tran_khung_gio_chi_cho_phep_dung_cac_chuyen_doi_trong_dac_ta()
    {
        foreach (SlotStatus from in Enum.GetValues<SlotStatus>())
            foreach (SlotStatus to in Enum.GetValues<SlotStatus>())
                Assert.True(AllowedSlot.Contains((from, to)) == AppointmentStateMachine.CanSlotTransition(from, to),
                    $"Khung giờ {from} → {to}: kỳ vọng {AllowedSlot.Contains((from, to))}");
    }

    [Fact]
    public void Lich_da_huy_hoac_that_bai_la_trang_thai_cuoi()
    {
        foreach (AppointmentStatus terminal in new[] { AppointmentStatus.CANCELLED, AppointmentStatus.FAILED })
            foreach (AppointmentStatus to in Enum.GetValues<AppointmentStatus>())
                Assert.False(AppointmentStateMachine.CanTransition(terminal, to), $"{terminal} → {to} phải bị cấm");
    }
}
