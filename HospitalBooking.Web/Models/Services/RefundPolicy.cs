using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Services;

public record RefundCalculationResult(bool Allowed, int Percent, decimal Amount, string Message);

public static class RefundPolicy
{
    public static RefundCalculationResult Calculate(
        Appointment appointment,
        DateTime slotStartAtUtc,
        Payment? payment,
        DateTime nowUtc,
        CancelSource cancelSource,
        RefundOptions refundOptions,
        BookingOptions bookingOptions)
    {
        if (appointment.Status == AppointmentStatus.SLOT_HELD)
            return new RefundCalculationResult(true, 0, 0, "Lịch chưa thanh toán, hủy để nhả khung giờ.");

        if (appointment.Status != AppointmentStatus.CONFIRMED)
            return new RefundCalculationResult(false, 0, 0, "Chỉ có thể hủy lịch đang giữ chỗ hoặc đã xác nhận.");

        var paidAmount = payment is not null && payment.Status == PaymentStatus.SUCCESS ? payment.Amount : 0m;

        if (cancelSource == CancelSource.HOSPITAL)
        {
            return new RefundCalculationResult(
                true,
                100,
                paidAmount,
                paidAmount > 0 ? $"Bệnh viện hủy lịch: hoàn 100% = {paidAmount:N0} ₫" : "Bệnh viện hủy lịch.");
        }

        var hoursRemaining = (slotStartAtUtc - nowUtc).TotalHours;
        if (hoursRemaining < bookingOptions.CancelBeforeHours)
        {
            return new RefundCalculationResult(
                false,
                0,
                0,
                $"Không thể hủy khi còn dưới {bookingOptions.CancelBeforeHours} giờ trước giờ khám. Vui lòng liên hệ quầy tiếp nhận.");
        }

        if (paidAmount <= 0)
            return new RefundCalculationResult(true, 0, 0, "Hủy lịch thành công (không có khoản thanh toán cần hoàn).");

        if (hoursRemaining >= refundOptions.FullRefundBeforeHours)
        {
            return new RefundCalculationResult(true, 100, paidAmount, $"Hoàn 100% = {paidAmount:N0} ₫");
        }

        var percent = Math.Clamp(refundOptions.PartialRefundPercent, 0, 100);
        var amount = Math.Floor(paidAmount * percent / 100m);
        return new RefundCalculationResult(true, percent, amount, $"Hoàn {percent}% = {amount:N0} ₫");
    }
}
