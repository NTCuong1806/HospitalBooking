using HospitalBooking.Web.Models.Entities;

namespace HospitalBooking.Web.Models.Interfaces;

public interface ISlotRepository
{
    Task<bool> TryHoldAsync(int slotId, string userId, DateTime nowUtc, DateTime heldUntilUtc, CancellationToken ct = default);
    Task<bool> ReleaseHeldSlotAsync(int slotId, string? expectedHeldByUserId = null, CancellationToken ct = default);
    Task<bool> ReleaseBookedSlotAsync(int slotId, CancellationToken ct = default);
    Task<bool> MarkSlotBookedAsync(int slotId, string userId, DateTime nowUtc, CancellationToken ct = default);
    /// <summary>Thanh toán muộn (RB-12): khung còn trống, hoặc chỉ còn giữ chỗ của chính người này đã quá hạn.</summary>
    Task<bool> TryBookLatePaymentSlotAsync(int slotId, string userId, DateTime nowUtc, CancellationToken ct = default);
    Task<int> ReleaseExpiredSlotsAsync(DateTime nowUtc, CancellationToken ct = default);
    Task<TimeSlot?> GetByIdWithDetailsAsync(int slotId, CancellationToken ct = default);
    Task<IReadOnlyList<TimeSlot>> GetSlotsForDoctorRangeAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}
