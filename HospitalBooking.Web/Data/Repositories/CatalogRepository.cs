using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class CatalogRepository : ICatalogRepository
{
    private readonly BookingDbContext _db;

    public CatalogRepository(BookingDbContext db)
    {
        _db = db;
    }

    // Specialties
    public async Task<PagedResult<Specialty>> GetSpecialtiesPagedAsync(string? search, bool? isActive, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Specialties.AsNoTracking().Include(s => s.Doctors).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s => s.Name.Contains(term));
        }
        if (isActive.HasValue)
            query = query.Where(s => s.IsActive == isActive.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(s => s.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Specialty> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<IReadOnlyList<Specialty>> GetActiveSpecialtiesAsync(CancellationToken ct = default)
        => await _db.Specialties.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(ct);

    public Task<Specialty?> GetSpecialtyByIdAsync(int id, CancellationToken ct = default)
        => _db.Specialties.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> SpecialtyNameExistsAsync(string name, int? excludeId = null, CancellationToken ct = default)
        => _db.Specialties.AnyAsync(s => s.Name == name && (!excludeId.HasValue || s.Id != excludeId.Value), ct);

    public Task<bool> SpecialtyHasActiveDoctorsAsync(int specialtyId, CancellationToken ct = default)
        => _db.Doctors.AnyAsync(d => d.SpecialtyId == specialtyId && d.IsActive, ct);

    public Task AddSpecialtyAsync(Specialty specialty, CancellationToken ct = default)
    {
        _db.Specialties.Add(specialty);
        return Task.CompletedTask;
    }

    // Rooms
    public async Task<PagedResult<Room>> GetRoomsPagedAsync(string? search, bool? isActive, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Rooms.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(r => r.Code.Contains(term) || r.Name.Contains(term));
        }
        if (isActive.HasValue)
            query = query.Where(r => r.IsActive == isActive.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(r => r.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Room> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<IReadOnlyList<Room>> GetActiveRoomsAsync(CancellationToken ct = default)
        => await _db.Rooms.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.Code).ToListAsync(ct);

    public Task<Room?> GetRoomByIdAsync(int id, CancellationToken ct = default)
        => _db.Rooms.FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<bool> RoomCodeExistsAsync(string code, int? excludeId = null, CancellationToken ct = default)
        => _db.Rooms.AnyAsync(r => r.Code == code && (!excludeId.HasValue || r.Id != excludeId.Value), ct);

    public Task<bool> RoomHasFutureSchedulesAsync(int roomId, DateOnly fromDate, CancellationToken ct = default)
        => _db.WorkSchedules.AnyAsync(w => w.RoomId == roomId && w.WorkDate >= fromDate && w.Status == WorkScheduleStatus.ACTIVE, ct);

    public Task AddRoomAsync(Room room, CancellationToken ct = default)
    {
        _db.Rooms.Add(room);
        return Task.CompletedTask;
    }

    // Doctors
    public async Task<PagedResult<Doctor>> GetDoctorsPagedAsync(string? search, int? specialtyId, bool? isActive, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Doctors.AsNoTracking().Include(d => d.Specialty).Include(d => d.User).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(d => d.FullName.Contains(term) || (d.HisDoctorCode != null && d.HisDoctorCode.Contains(term)));
        }
        if (specialtyId.HasValue)
            query = query.Where(d => d.SpecialtyId == specialtyId.Value);
        if (isActive.HasValue)
            query = query.Where(d => d.IsActive == isActive.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(d => d.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Doctor> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<IReadOnlyList<Doctor>> GetActiveDoctorsAsync(int? specialtyId = null, CancellationToken ct = default)
    {
        var query = _db.Doctors.AsNoTracking().Include(d => d.Specialty).Where(d => d.IsActive);
        if (specialtyId.HasValue)
            query = query.Where(d => d.SpecialtyId == specialtyId.Value);
        return await query.OrderBy(d => d.FullName).ToListAsync(ct);
    }

    public Task<Doctor?> GetDoctorByIdAsync(int id, CancellationToken ct = default)
        => _db.Doctors.Include(d => d.Specialty).FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<Doctor?> GetDoctorByUserIdAsync(string userId, CancellationToken ct = default)
        => _db.Doctors.Include(d => d.Specialty).FirstOrDefaultAsync(d => d.UserId == userId, ct);

    public Task<bool> HisDoctorCodeExistsAsync(string hisCode, int? excludeId = null, CancellationToken ct = default)
        => _db.Doctors.AnyAsync(d => d.HisDoctorCode == hisCode && (!excludeId.HasValue || d.Id != excludeId.Value), ct);

    public Task<bool> DoctorHasFutureAppointmentsAsync(int doctorId, DateTime fromUtc, CancellationToken ct = default)
        => _db.Appointments.AnyAsync(a =>
            a.TimeSlot!.DoctorId == doctorId &&
            a.TimeSlot.StartAt >= fromUtc &&
            (a.Status == AppointmentStatus.SLOT_HELD || a.Status == AppointmentStatus.CONFIRMED), ct);

    public async Task<IReadOnlyList<AppUser>> GetLinkableDoctorAccountsAsync(int? doctorId, CancellationToken ct = default)
        => await _db.Users.AsNoTracking()
            .Where(u => _db.Doctors.Any(d => d.Id == doctorId && d.UserId == u.Id) // tài khoản đang liên kết luôn có mặt, để lưu biểu mẫu không vô tình gỡ
                || (u.IsActive
                    && _db.UserRoles.Any(ur => ur.UserId == u.Id && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Doctor"))
                    && !_db.Doctors.Any(d => d.UserId == u.Id)))
            .OrderBy(u => u.Email)
            .ToListAsync(ct);

    public Task AddDoctorAsync(Doctor doctor, CancellationToken ct = default)
    {
        _db.Doctors.Add(doctor);
        return Task.CompletedTask;
    }

    // WorkSchedules & TimeSlots
    public async Task<PagedResult<WorkSchedule>> GetWorkSchedulesPagedAsync(int? doctorId, int? roomId, DateOnly? fromDate, DateOnly? toDate, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.WorkSchedules.AsNoTracking()
            .Include(w => w.Doctor).ThenInclude(d => d!.Specialty)
            .Include(w => w.Room)
            .Include(w => w.TimeSlots)
            .AsQueryable();

        if (doctorId.HasValue)
            query = query.Where(w => w.DoctorId == doctorId.Value);
        if (roomId.HasValue)
            query = query.Where(w => w.RoomId == roomId.Value);
        if (fromDate.HasValue)
            query = query.Where(w => w.WorkDate >= fromDate.Value);
        if (toDate.HasValue)
            query = query.Where(w => w.WorkDate <= toDate.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(w => w.WorkDate).ThenBy(w => w.StartTime)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<WorkSchedule> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public Task<WorkSchedule?> GetWorkScheduleByIdAsync(int id, bool includeSlots = false, CancellationToken ct = default)
    {
        var query = _db.WorkSchedules
            .Include(w => w.Doctor).ThenInclude(d => d!.Specialty)
            .Include(w => w.Room)
            .AsQueryable();

        if (includeSlots)
            query = query.Include(w => w.TimeSlots);

        return query.FirstOrDefaultAsync(w => w.Id == id, ct);
    }

    public Task<WorkSchedule?> FindConflictingScheduleAsync(int doctorId, int roomId, DateOnly workDate, TimeOnly startTime, TimeOnly endTime, int? excludeId = null, CancellationToken ct = default)
        => _db.WorkSchedules.AsNoTracking()
            .Include(w => w.Doctor)
            .Include(w => w.Room)
            .FirstOrDefaultAsync(w =>
                w.Status == WorkScheduleStatus.ACTIVE &&
                w.WorkDate == workDate &&
                (!excludeId.HasValue || w.Id != excludeId.Value) &&
                (w.DoctorId == doctorId || w.RoomId == roomId) &&
                w.StartTime < endTime && startTime < w.EndTime, ct);

    public Task<bool> ScheduleHasActiveAppointmentsAsync(int workScheduleId, CancellationToken ct = default)
        => _db.Appointments.AnyAsync(a =>
            a.TimeSlot!.WorkScheduleId == workScheduleId &&
            (a.Status == AppointmentStatus.SLOT_HELD || a.Status == AppointmentStatus.CONFIRMED), ct);

    public async Task<IReadOnlyList<WorkSchedule>> GetActiveSchedulesInRangeAsync(DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
        => await _db.WorkSchedules
            .Where(w => w.Status == WorkScheduleStatus.ACTIVE && w.WorkDate >= fromDate && w.WorkDate <= toDate)
            .OrderBy(w => w.WorkDate).ThenBy(w => w.StartTime)
            .ToListAsync(ct);

    public Task AddWorkScheduleAsync(WorkSchedule schedule, CancellationToken ct = default)
    {
        _db.WorkSchedules.Add(schedule);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<TimeSlot>> GetSlotsByScheduleIdAsync(int scheduleId, CancellationToken ct = default)
        => await _db.TimeSlots.AsNoTracking()
            .Where(s => s.WorkScheduleId == scheduleId)
            .OrderBy(s => s.StartAt)
            .ToListAsync(ct);

    public Task<TimeSlot?> GetSlotByIdAsync(int slotId, CancellationToken ct = default)
        => _db.TimeSlots.FirstOrDefaultAsync(s => s.Id == slotId, ct);

    public async Task<HashSet<(int DoctorId, DateTime StartAt)>> GetExistingDoctorSlotStartsAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var list = await _db.TimeSlots.AsNoTracking()
            .Where(s => s.DoctorId == doctorId && s.StartAt >= fromUtc && s.StartAt < toUtc)
            .Select(s => s.StartAt)
            .ToListAsync(ct);

        return list.Select(dt => (doctorId, dt)).ToHashSet();
    }

    public async Task<HashSet<(int RoomId, DateTime StartAt)>> GetExistingRoomSlotStartsAsync(int roomId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var list = await _db.TimeSlots.AsNoTracking()
            .Where(s => s.RoomId == roomId && s.StartAt >= fromUtc && s.StartAt < toUtc)
            .Select(s => s.StartAt)
            .ToListAsync(ct);

        return list.Select(dt => (roomId, dt)).ToHashSet();
    }

    public async Task<HashSet<int>> GetSlotIdsWithAppointmentsAsync(int scheduleId, CancellationToken ct = default)
        => (await _db.Appointments
            .Where(a => a.TimeSlot!.WorkScheduleId == scheduleId)
            .Select(a => a.TimeSlotId)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();

    public void RemoveTimeSlots(IEnumerable<TimeSlot> slots) => _db.TimeSlots.RemoveRange(slots);

    public Task AddTimeSlotsAsync(IEnumerable<TimeSlot> slots, CancellationToken ct = default)
    {
        _db.TimeSlots.AddRange(slots);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<Specialty>> GetActiveSpecialtiesWithDoctorsAsync(string? search, CancellationToken ct = default)
    {
        var query = _db.Specialties.AsNoTracking()
            .Include(s => s.Doctors.Where(d => d.IsActive))
            .Where(s => s.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s => s.Name.Contains(term) || (s.Description != null && s.Description.Contains(term)));
        }

        return await query.OrderBy(s => s.Name).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<(Doctor Doctor, int AvailableCount)>> GetActiveDoctorsWithSlotCountAsync(
        int? specialtyId, string? search, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var query = _db.Doctors.AsNoTracking()
            .Include(d => d.Specialty)
            .Where(d => d.IsActive && d.Specialty!.IsActive);

        if (specialtyId.HasValue)
            query = query.Where(d => d.SpecialtyId == specialtyId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(d => d.FullName.Contains(term) || d.Specialty!.Name.Contains(term));
        }

        var doctors = await query.OrderBy(d => d.FullName).ToListAsync(ct);
        var doctorIds = doctors.Select(d => d.Id).ToList();

        var counts = await _db.TimeSlots.AsNoTracking()
            .Where(s => doctorIds.Contains(s.DoctorId)
                && s.StartAt >= fromUtc && s.StartAt <= toUtc
                && s.Status == SlotStatus.AVAILABLE
                && s.Quota == SlotQuota.ONLINE)
            .GroupBy(s => s.DoctorId)
            .Select(g => new { DoctorId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DoctorId, x => x.Count, ct);

        return doctors
            .Select(d => (d, counts.GetValueOrDefault(d.Id, 0)))
            .ToList();
    }

    public async Task<HashSet<DateOnly>> GetDoctorScheduledDatesAsync(int doctorId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var dates = await _db.WorkSchedules.AsNoTracking()
            .Where(w => w.DoctorId == doctorId
                && w.Status == WorkScheduleStatus.ACTIVE
                && w.WorkDate >= fromDate && w.WorkDate <= toDate)
            .Select(w => w.WorkDate)
            .Distinct()
            .ToListAsync(ct);

        return dates.ToHashSet();
    }

    public async Task<IReadOnlyList<TimeSlot>> GetDoctorSlotsInRangeAsync(int doctorId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        => await _db.TimeSlots.AsNoTracking()
            .Include(s => s.Room)
            .Where(s => s.DoctorId == doctorId && s.StartAt >= fromUtc && s.StartAt < toUtc)
            .OrderBy(s => s.StartAt)
            .ToListAsync(ct);
}
