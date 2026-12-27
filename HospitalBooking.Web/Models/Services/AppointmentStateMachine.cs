using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Services;

public static class AppointmentStateMachine
{
    public static bool CanTransition(AppointmentStatus from, AppointmentStatus to) => (from, to) switch
    {
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.CONFIRMED) => true,
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.EXPIRED) => true,
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.FAILED) => true,
        (AppointmentStatus.SLOT_HELD, AppointmentStatus.CANCELLED) => true,
        (AppointmentStatus.CONFIRMED, AppointmentStatus.CANCELLED) => true,
        (AppointmentStatus.EXPIRED, AppointmentStatus.CONFIRMED) => true, // thanh toán muộn, khung còn trống (I05)
        _ => false
    };

    public static bool CanSlotTransition(SlotStatus from, SlotStatus to) => (from, to) switch
    {
        (SlotStatus.AVAILABLE, SlotStatus.HELD) => true,
        (SlotStatus.HELD, SlotStatus.BOOKED) => true,
        (SlotStatus.HELD, SlotStatus.AVAILABLE) => true,
        (SlotStatus.BOOKED, SlotStatus.AVAILABLE) => true,
        (SlotStatus.AVAILABLE, SlotStatus.BLOCKED) => true,
        (SlotStatus.HELD, SlotStatus.BLOCKED) => true,
        (SlotStatus.BOOKED, SlotStatus.BLOCKED) => true,
        (SlotStatus.BLOCKED, SlotStatus.AVAILABLE) => true,
        _ => false
    };
}
