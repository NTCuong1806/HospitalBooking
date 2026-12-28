using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;

namespace HospitalBooking.Web.Models.Interfaces;

public interface ICatalogRepository
{
    // Specialties
    Task<PagedResult<Specialty>> GetSpecialtiesPagedAsync(string? search, bool? isActive, int page, int pageSize, CancellationToken ct = default);
    Task<IReadOnlyList<Specialty>> GetActiveSpecialtiesAsync(CancellationToken ct = default);
    Task<Specialty?> GetSpecialtyByIdAsync(int id, CancellationToken ct = default);
    Task<bool> SpecialtyNameExistsAsync(string name, int? excludeId = null, CancellationToken ct = default);
    Task<bool> SpecialtyHasActiveDoctorsAsync(int specialtyId, CancellationToken ct = default);
    Task AddSpecialtyAsync(Specialty specialty, CancellationToken ct = default);

    // Rooms
    Task<PagedResult<Room>> GetRoomsPagedAsync(string? search, bool? isActive, int page, int pageSize, CancellationToken ct = default);
    Task<IReadOnlyList<Room>> GetActiveRoomsAsync(CancellationToken ct = default);
    Task<Room?> GetRoomByIdAsync(int id, CancellationToken ct = default);
    Task<bool> RoomCodeExistsAsync(string code, int? excludeId = null, CancellationToken ct = default);
    Task<bool> RoomHasFutureSchedulesAsync(int roomId, DateOnly fromDate, CancellationToken ct = default);
    Task AddRoomAsync(Room room, CancellationToken ct = default);

    // Doctors
    Task<PagedResult<Doctor>> GetDoctorsPagedAsync(string? search, int? specialtyId, bool? isActive, int page, int pageSize, CancellationToken ct = default);
    Task<IReadOnlyList<Doctor>> GetActiveDoctorsAsync(int? specialtyId = null, CancellationToken ct = default);
    Task<Doctor?> GetDoctorByIdAsync(int id, CancellationToken ct = default);
    Task<Doctor?> GetDoctorByUserIdAsync(string userId, CancellationToken ct = default);
    Task<bool> HisDoctorCodeExistsAsync(string hisCode, int? excludeId = null, CancellationToken ct = default);
    Task<bool> DoctorHasFutureAppointmentsAsync(int doctorId, DateTime fromUtc, CancellationToken ct = default);
    /// <summary>Tài khoản vai trò Doctor đang hoạt động và chưa liên kết, cộng với tài khoản hiện tại của bác sĩ <paramref name="doctorId"/>.</summary>
    Task<IReadOnlyList<AppUser>> GetLinkableDoctorAccountsAsync(int? doctorId, CancellationToken ct = default);
    Task AddDoctorAsync(Doctor doctor, CancellationToken ct = default);

    // WorkSchedules & TimeSlots
    Task<PagedResult<WorkSchedule>> GetWorkSchedulesPagedAsync(int? doctorId, int? roomId, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default);
    Task<WorkSchedule?> GetWorkScheduleByIdAsync(int id, bool includeSlots = false, CancellationToken ct = default);
    Task<WorkSchedule?> FindConflictingScheduleAsync(int doctorId, int roomId, DateOnly workDate, TimeOnly startTime, TimeOnly endTime, int? excludeId = null, CancellationToken ct = default);
    Task<bool> ScheduleHasActiveAppointmentsAsync(int workScheduleId, CancellationToken ct = default);
    Task<IReadOnlyList<WorkSchedule>> GetActiveSchedulesInRangeAsync(DateOnly fromDate, DateOnly toDate, CancellationToken ct = default);
    Task AddWorkScheduleAsync(WorkSchedule schedule, CancellationToken ct = default);

    Task<IReadOnlyList<TimeSlot>> GetSlotsByScheduleIdAsync(int scheduleId, CancellationToken ct = default);
    Task<TimeSlot?> GetSlotByIdAsync(int slotId, CancellationToken ct = default);
    Task<HashSet<(int DoctorId, DateTime StartAt)>> GetExistingDoctorSlotStartsAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<HashSet<(int RoomId, DateTime StartAt)>> GetExistingRoomSlotStartsAsync(int roomId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    /// <summary>Các khung của ca đang được ít nhất một lịch hẹn (kể cả đã hủy) tham chiếu, nên không xóa được.</summary>
    Task<HashSet<int>> GetSlotIdsWithAppointmentsAsync(int scheduleId, CancellationToken ct = default);
    void RemoveTimeSlots(IEnumerable<TimeSlot> slots);
    Task AddTimeSlotsAsync(IEnumerable<TimeSlot> slots, CancellationToken ct = default);

    // Public catalog lookups (S01, S04-S06)
    Task<IReadOnlyList<Specialty>> GetActiveSpecialtiesWithDoctorsAsync(string? search, CancellationToken ct = default);
    Task<IReadOnlyList<(Doctor Doctor, int AvailableCount)>> GetActiveDoctorsWithSlotCountAsync(int? specialtyId, string? search, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<HashSet<DateOnly>> GetDoctorScheduledDatesAsync(int doctorId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default);
    Task<IReadOnlyList<TimeSlot>> GetDoctorSlotsInRangeAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}
