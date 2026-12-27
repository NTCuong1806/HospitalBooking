using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Xunit;

namespace HospitalBooking.Tests.Unit;

/// <summary>U01: chuyển trạng thái hợp lệ và không hợp lệ của lịch hẹn và khung giờ.</summary>
public class StateMachineTests
{
    [Theory]
    [InlineData(AppointmentStatus.SLOT_HELD, AppointmentStatus.CONFIRMED, true)]
    [InlineData(AppointmentStatus.SLOT_HELD, AppointmentStatus.EXPIRED, true)]
    [InlineData(AppointmentStatus.CONFIRMED, AppointmentStatus.CANCELLED, true)]
    [InlineData(AppointmentStatus.CONFIRMED, AppointmentStatus.SLOT_HELD, false)]
    [InlineData(AppointmentStatus.CANCELLED, AppointmentStatus.CONFIRMED, false)]
    [InlineData(AppointmentStatus.EXPIRED, AppointmentStatus.CONFIRMED, true)]
    public void Chuyen_trang_thai_lich_hen(AppointmentStatus from, AppointmentStatus to, bool expected)
        => Assert.Equal(expected, AppointmentStateMachine.CanTransition(from, to));

    [Theory]
    [InlineData(SlotStatus.AVAILABLE, SlotStatus.HELD, true)]
    [InlineData(SlotStatus.HELD, SlotStatus.BOOKED, true)]
    [InlineData(SlotStatus.HELD, SlotStatus.AVAILABLE, true)]
    [InlineData(SlotStatus.BOOKED, SlotStatus.HELD, false)]
    [InlineData(SlotStatus.BOOKED, SlotStatus.AVAILABLE, true)]
    [InlineData(SlotStatus.AVAILABLE, SlotStatus.BOOKED, false)]
    public void Chuyen_trang_thai_khung_gio(SlotStatus from, SlotStatus to, bool expected)
        => Assert.Equal(expected, AppointmentStateMachine.CanSlotTransition(from, to));
}
