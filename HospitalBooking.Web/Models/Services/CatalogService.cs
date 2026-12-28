using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Models.Services;

public class CatalogService
{
    private readonly ICatalogRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;
    private readonly BookingOptions _bookingOptions;
    private readonly IMemoryCache _cache;
    private static CancellationTokenSource _cacheVersion = new();
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    public CatalogService(
        ICatalogRepository repo,
        IUnitOfWork uow,
        IAuditLog audit,
        IClock clock,
        IOptions<BookingOptions> bookingOptions,
        IMemoryCache cache)
    {
        _repo = repo;
        _uow = uow;
        _audit = audit;
        _clock = clock;
        _bookingOptions = bookingOptions.Value;
        _cache = cache;
    }

    private async Task<T> CachedAsync<T>(string key, Func<Task<T>> factory)
    {
        if (_cache.TryGetValue(key, out T? hit) && hit is not null) return hit;
        var value = await factory();
        var options = new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheTtl };
        options.AddExpirationToken(new Microsoft.Extensions.Primitives.CancellationChangeToken(_cacheVersion.Token));
        _cache.Set(key, value, options);
        return value;
    }

    // Danh mục chuyên khoa, bác sĩ ít thay đổi nên được lưu đệm; mọi thao tác ghi làm mất hiệu lực toàn bộ.
    public static void InvalidateCatalogCache()
    {
        var old = Interlocked.Exchange(ref _cacheVersion, new CancellationTokenSource());
        old.Cancel();
        old.Dispose();
    }

    // ==================== CHUYÊN KHOA ====================

    public Task<PagedResult<Specialty>> GetSpecialtiesPagedAsync(string? search, bool? isActive, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _repo.GetSpecialtiesPagedAsync(search, isActive, Math.Max(1, page), pageSize, ct);

    public Task<IReadOnlyList<Specialty>> GetActiveSpecialtiesAsync(CancellationToken ct = default)
        => CachedAsync("catalog:specialties:active", () => _repo.GetActiveSpecialtiesAsync(ct));

    public Task<Specialty?> GetSpecialtyByIdAsync(int id, CancellationToken ct = default)
        => _repo.GetSpecialtyByIdAsync(id, ct);

    public async Task<ServiceResult<Specialty>> CreateSpecialtyAsync(string name, string? description, decimal fee, bool isActive, string? actorUserId, CancellationToken ct = default)
    {
        var cleanName = name.Trim();
        if (await _repo.SpecialtyNameExistsAsync(cleanName, null, ct))
            return ServiceResult<Specialty>.Fail($"Chuyên khoa \"{cleanName}\" đã tồn tại.");

        var entity = new Specialty
        {
            Name = cleanName,
            Description = description?.Trim(),
            ConsultationFee = fee,
            IsActive = isActive
        };

        await _repo.AddSpecialtyAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(actorUserId, "SPECIALTY_CREATED", nameof(Specialty), entity.Id.ToString(), cleanName, ct);
        await _uow.SaveChangesAsync(ct);

        InvalidateCatalogCache();

        return ServiceResult<Specialty>.Ok(entity, "Đã thêm chuyên khoa mới.");
    }

    public async Task<ServiceResult> UpdateSpecialtyAsync(int id, string name, string? description, decimal fee, bool isActive, string? actorUserId, CancellationToken ct = default)
    {
        var entity = await _repo.GetSpecialtyByIdAsync(id, ct);
        if (entity is null)
            return ServiceResult.Fail("Không tìm thấy chuyên khoa.");

        var cleanName = name.Trim();
        if (await _repo.SpecialtyNameExistsAsync(cleanName, id, ct))
            return ServiceResult.Fail($"Chuyên khoa \"{cleanName}\" đã tồn tại.");

        if (!isActive && entity.IsActive && await _repo.SpecialtyHasActiveDoctorsAsync(id, ct))
            return ServiceResult.Fail("Không thể ngừng hoạt động chuyên khoa vì vẫn còn bác sĩ đang hoạt động.");

        entity.Name = cleanName;
        entity.Description = description?.Trim();
        entity.ConsultationFee = fee;
        entity.IsActive = isActive;

        await _audit.LogAsync(actorUserId, "SPECIALTY_UPDATED", nameof(Specialty), id.ToString(), cleanName, ct);
        await _uow.SaveChangesAsync(ct);
        InvalidateCatalogCache();
        return ServiceResult.Ok("Đã cập nhật chuyên khoa.");
    }

    public async Task<ServiceResult> SoftDeleteSpecialtyAsync(int id, string? actorUserId, CancellationToken ct = default)
    {
        var entity = await _repo.GetSpecialtyByIdAsync(id, ct);
        if (entity is null)
            return ServiceResult.Fail("Không tìm thấy chuyên khoa.");

        if (await _repo.SpecialtyHasActiveDoctorsAsync(id, ct))
            return ServiceResult.Fail("Không thể xóa chuyên khoa vì vẫn còn bác sĩ đang hoạt động thuộc chuyên khoa này.");

        entity.IsActive = false;
        await _audit.LogAsync(actorUserId, "SPECIALTY_DEACTIVATED", nameof(Specialty), id.ToString(), entity.Name, ct);
        await _uow.SaveChangesAsync(ct);
        InvalidateCatalogCache();
        return ServiceResult.Ok($"Đã ngừng hoạt động chuyên khoa \"{entity.Name}\".");
    }

    // ==================== PHÒNG KHÁM ====================

    public Task<PagedResult<Room>> GetRoomsPagedAsync(string? search, bool? isActive, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _repo.GetRoomsPagedAsync(search, isActive, Math.Max(1, page), pageSize, ct);

    public Task<IReadOnlyList<Room>> GetActiveRoomsAsync(CancellationToken ct = default)
        => _repo.GetActiveRoomsAsync(ct);

    public Task<Room?> GetRoomByIdAsync(int id, CancellationToken ct = default)
        => _repo.GetRoomByIdAsync(id, ct);

    public async Task<ServiceResult<Room>> CreateRoomAsync(string code, string name, string? location, bool isActive, string? actorUserId, CancellationToken ct = default)
    {
        var cleanCode = code.Trim().ToUpperInvariant();
        if (await _repo.RoomCodeExistsAsync(cleanCode, null, ct))
            return ServiceResult<Room>.Fail($"Mã phòng \"{cleanCode}\" đã tồn tại.");

        var entity = new Room
        {
            Code = cleanCode,
            Name = name.Trim(),
            Location = location?.Trim(),
            IsActive = isActive
        };

        await _repo.AddRoomAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(actorUserId, "ROOM_CREATED", nameof(Room), entity.Id.ToString(), cleanCode, ct);
        await _uow.SaveChangesAsync(ct);

        return ServiceResult<Room>.Ok(entity, "Đã thêm phòng khám mới.");
    }

    public async Task<ServiceResult> UpdateRoomAsync(int id, string code, string name, string? location, bool isActive, string? actorUserId, CancellationToken ct = default)
    {
        var entity = await _repo.GetRoomByIdAsync(id, ct);
        if (entity is null)
            return ServiceResult.Fail("Không tìm thấy phòng khám.");

        var cleanCode = code.Trim().ToUpperInvariant();
        if (await _repo.RoomCodeExistsAsync(cleanCode, id, ct))
            return ServiceResult.Fail($"Mã phòng \"{cleanCode}\" đã tồn tại.");

        if (!isActive && entity.IsActive && await _repo.RoomHasFutureSchedulesAsync(id, _clock.VnToday, ct))
            return ServiceResult.Fail("Không thể ngừng hoạt động phòng khám vì còn lịch làm việc trong tương lai.");

        entity.Code = cleanCode;
        entity.Name = name.Trim();
        entity.Location = location?.Trim();
        entity.IsActive = isActive;

        await _audit.LogAsync(actorUserId, "ROOM_UPDATED", nameof(Room), id.ToString(), cleanCode, ct);
        await _uow.SaveChangesAsync(ct);
        return ServiceResult.Ok("Đã cập nhật phòng khám.");
    }

    public async Task<ServiceResult> SoftDeleteRoomAsync(int id, string? actorUserId, CancellationToken ct = default)
    {
        var entity = await _repo.GetRoomByIdAsync(id, ct);
        if (entity is null)
            return ServiceResult.Fail("Không tìm thấy phòng khám.");

        if (await _repo.RoomHasFutureSchedulesAsync(id, _clock.VnToday, ct))
            return ServiceResult.Fail("Không thể xóa phòng khám vì còn lịch làm việc tương lai.");

        entity.IsActive = false;
        await _audit.LogAsync(actorUserId, "ROOM_DEACTIVATED", nameof(Room), id.ToString(), entity.Code, ct);
        await _uow.SaveChangesAsync(ct);
        return ServiceResult.Ok($"Đã ngừng hoạt động phòng \"{entity.Code}\".");
    }

    // ==================== BÁC SĨ ====================

    public Task<PagedResult<Doctor>> GetDoctorsPagedAsync(string? search, int? specialtyId, bool? isActive, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _repo.GetDoctorsPagedAsync(search, specialtyId, isActive, Math.Max(1, page), pageSize, ct);

    public Task<IReadOnlyList<Doctor>> GetActiveDoctorsAsync(int? specialtyId = null, CancellationToken ct = default)
        => CachedAsync($"catalog:doctors:active:{specialtyId}", () => _repo.GetActiveDoctorsAsync(specialtyId, ct));

    public Task<Doctor?> GetDoctorByIdAsync(int id, CancellationToken ct = default)
        => _repo.GetDoctorByIdAsync(id, ct);

    public Task<Doctor?> GetDoctorByUserIdAsync(string userId, CancellationToken ct = default)
        => _repo.GetDoctorByUserIdAsync(userId, ct);

    private const string AccountNotLinkableMessage = "Tài khoản đăng nhập không hợp lệ: phải có vai trò Doctor, đang hoạt động và chưa liên kết với bác sĩ khác.";

    /// <summary>Các tài khoản có thể chọn khi liên kết với bác sĩ (gồm tài khoản đang liên kết với chính bác sĩ đó).</summary>
    public Task<IReadOnlyList<AppUser>> GetLinkableDoctorAccountsAsync(int? doctorId, CancellationToken ct = default)
        => _repo.GetLinkableDoctorAccountsAsync(doctorId, ct);

    private static string? NormalizeAccountId(string? userId) => string.IsNullOrWhiteSpace(userId) ? null : userId.Trim();

    private async Task<bool> IsLinkableAccountAsync(string userId, int? doctorId, CancellationToken ct)
        => (await _repo.GetLinkableDoctorAccountsAsync(doctorId, ct)).Any(u => u.Id == userId);

    public async Task<ServiceResult<Doctor>> CreateDoctorAsync(int specialtyId, string fullName, string? title, string? phone, string? email, string? hisCode, bool isActive, string? userId, string? actorUserId, CancellationToken ct = default)
    {
        var cleanHis = string.IsNullOrWhiteSpace(hisCode) ? null : hisCode.Trim().ToUpperInvariant();
        if (cleanHis is not null && await _repo.HisDoctorCodeExistsAsync(cleanHis, null, ct))
            return ServiceResult<Doctor>.Fail($"Mã HIS bác sĩ \"{cleanHis}\" đã tồn tại.");

        var account = NormalizeAccountId(userId);
        if (account is not null && !await IsLinkableAccountAsync(account, null, ct))
            return ServiceResult<Doctor>.Fail(AccountNotLinkableMessage);

        var entity = new Doctor
        {
            SpecialtyId = specialtyId,
            FullName = fullName.Trim(),
            Title = title?.Trim(),
            Phone = phone?.Trim(),
            Email = email?.Trim(),
            HisDoctorCode = cleanHis,
            UserId = account,
            IsActive = isActive
        };

        await _repo.AddDoctorAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(actorUserId, "DOCTOR_CREATED", nameof(Doctor), entity.Id.ToString(), entity.FullName, ct);
        await _uow.SaveChangesAsync(ct);

        InvalidateCatalogCache();

        return ServiceResult<Doctor>.Ok(entity, "Đã thêm bác sĩ mới.");
    }

    public async Task<ServiceResult> UpdateDoctorAsync(int id, int specialtyId, string fullName, string? title, string? phone, string? email, string? hisCode, bool isActive, string? userId, string? actorUserId, CancellationToken ct = default)
    {
        var entity = await _repo.GetDoctorByIdAsync(id, ct);
        if (entity is null)
            return ServiceResult.Fail("Không tìm thấy bác sĩ.");

        var cleanHis = string.IsNullOrWhiteSpace(hisCode) ? null : hisCode.Trim().ToUpperInvariant();
        if (cleanHis is not null && await _repo.HisDoctorCodeExistsAsync(cleanHis, id, ct))
            return ServiceResult.Fail($"Mã HIS bác sĩ \"{cleanHis}\" đã tồn tại.");

        if (!isActive && entity.IsActive && await _repo.DoctorHasFutureAppointmentsAsync(id, _clock.UtcNow, ct))
            return ServiceResult.Fail("Không thể ngừng hoạt động bác sĩ vì vẫn còn lịch hẹn tương lai.");

        var account = NormalizeAccountId(userId);
        if (account is not null && account != entity.UserId && !await IsLinkableAccountAsync(account, id, ct))
            return ServiceResult.Fail(AccountNotLinkableMessage);
        if (account != entity.UserId)
            await _audit.LogAsync(actorUserId, "DOCTOR_ACCOUNT_LINKED", nameof(Doctor), id.ToString(), $"UserId={account ?? "(gỡ)"}", ct);

        entity.UserId = account;
        entity.SpecialtyId = specialtyId;
        entity.FullName = fullName.Trim();
        entity.Title = title?.Trim();
        entity.Phone = phone?.Trim();
        entity.Email = email?.Trim();
        entity.HisDoctorCode = cleanHis;
        entity.IsActive = isActive;

        await _audit.LogAsync(actorUserId, "DOCTOR_UPDATED", nameof(Doctor), id.ToString(), entity.FullName, ct);
        await _uow.SaveChangesAsync(ct);
        InvalidateCatalogCache();
        return ServiceResult.Ok("Đã cập nhật thông tin bác sĩ.");
    }

    public async Task<ServiceResult> SoftDeleteDoctorAsync(int id, string? actorUserId, CancellationToken ct = default)
    {
        var entity = await _repo.GetDoctorByIdAsync(id, ct);
        if (entity is null)
            return ServiceResult.Fail("Không tìm thấy bác sĩ.");

        if (await _repo.DoctorHasFutureAppointmentsAsync(id, _clock.UtcNow, ct))
            return ServiceResult.Fail("Không thể xóa bác sĩ vì vẫn còn lịch hẹn tương lai.");

        entity.IsActive = false;
        await _audit.LogAsync(actorUserId, "DOCTOR_DEACTIVATED", nameof(Doctor), id.ToString(), entity.FullName, ct);
        await _uow.SaveChangesAsync(ct);
        InvalidateCatalogCache();
        return ServiceResult.Ok($"Đã ngừng hoạt động bác sĩ \"{entity.FullName}\".");
    }

    // ==================== LỊCH LÀM VIỆC & SINH KHUNG GIỜ ====================

    public Task<PagedResult<WorkSchedule>> GetWorkSchedulesPagedAsync(int? doctorId, int? roomId, DateOnly? fromDate, DateOnly? toDate, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _repo.GetWorkSchedulesPagedAsync(doctorId, roomId, fromDate, toDate, Math.Max(1, page), pageSize, ct);

    /// <summary>Các ca đang hiệu lực và chưa kết thúc của một bác sĩ trong 60 ngày tới, gần nhất trước.</summary>
    public async Task<IReadOnlyList<WorkSchedule>> GetUpcomingShiftsAsync(int doctorId, CancellationToken ct = default)
    {
        var today = _clock.VnToday;
        var paged = await _repo.GetWorkSchedulesPagedAsync(doctorId, null, today, today.AddDays(60), 1, 500, ct);
        return paged.Items
            .Where(w => w.Status == WorkScheduleStatus.ACTIVE && _clock.FromVnTime(w.WorkDate.ToDateTime(w.EndTime)) > _clock.UtcNow)
            .OrderBy(w => w.WorkDate).ThenBy(w => w.StartTime)
            .ToList();
    }

    public Task<WorkSchedule?> GetWorkScheduleByIdAsync(int id, bool includeSlots = false, CancellationToken ct = default)
        => _repo.GetWorkScheduleByIdAsync(id, includeSlots, ct);

    public async Task<ServiceResult<WorkSchedule>> CreateWorkScheduleAsync(
        int doctorId, int roomId, DateOnly workDate, TimeOnly startTime, TimeOnly endTime, int slotMinutes,
        bool generateSlotsNow, string? actorUserId, CancellationToken ct = default)
    {
        if (endTime <= startTime)
            return ServiceResult<WorkSchedule>.Fail("Giờ kết thúc phải lớn hơn giờ bắt đầu.");
        if (slotMinutes < 10 || slotMinutes > 60)
            return ServiceResult<WorkSchedule>.Fail("Thời lượng mỗi khung giờ phải từ 10 đến 60 phút.");
        if (workDate < _clock.VnToday)
            return ServiceResult<WorkSchedule>.Fail("Không thể tạo lịch làm việc cho ngày trong quá khứ.");

        var conflict = await _repo.FindConflictingScheduleAsync(doctorId, roomId, workDate, startTime, endTime, null, ct);
        if (conflict is not null)
        {
            var reason = conflict.DoctorId == doctorId
                ? $"Bác sĩ {conflict.Doctor?.FullName} đã có ca {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm} ngày {conflict.WorkDate:dd/MM/yyyy}."
                : $"Phòng {conflict.Room?.Code} đã có ca {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm} ngày {conflict.WorkDate:dd/MM/yyyy}.";
            return ServiceResult<WorkSchedule>.Fail($"Xung đột lịch làm việc: {reason}");
        }

        var schedule = new WorkSchedule
        {
            DoctorId = doctorId,
            RoomId = roomId,
            WorkDate = workDate,
            StartTime = startTime,
            EndTime = endTime,
            SlotMinutes = slotMinutes,
            Status = WorkScheduleStatus.ACTIVE
        };

        await _repo.AddWorkScheduleAsync(schedule, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(actorUserId, "WORKSCHEDULE_CREATED", nameof(WorkSchedule), schedule.Id.ToString(), $"{workDate:yyyy-MM-dd} {startTime:HH:mm}-{endTime:HH:mm}", ct);
        await _uow.SaveChangesAsync(ct);

        if (generateSlotsNow)
        {
            var gen = await GenerateSlotsForScheduleAsync(schedule.Id, actorUserId, ct);
            return ServiceResult<WorkSchedule>.Ok(schedule, $"Đã thêm lịch làm việc. {gen.SuccessMessage}");
        }

        return ServiceResult<WorkSchedule>.Ok(schedule, "Đã thêm lịch làm việc mới.");
    }

    public async Task<ServiceResult> UpdateWorkScheduleAsync(
        int id, int doctorId, int roomId, DateOnly workDate, TimeOnly startTime, TimeOnly endTime, int slotMinutes,
        string? actorUserId, CancellationToken ct = default)
    {
        var schedule = await _repo.GetWorkScheduleByIdAsync(id, includeSlots: true, ct);
        if (schedule is null)
            return ServiceResult.Fail("Không tìm thấy lịch làm việc.");
        if (schedule.Status == WorkScheduleStatus.CANCELLED)
            return ServiceResult.Fail("Không thể sửa ca làm việc đã hủy.");
        if (endTime <= startTime)
            return ServiceResult.Fail("Giờ kết thúc phải lớn hơn giờ bắt đầu.");
        if (slotMinutes < 10 || slotMinutes > 60)
            return ServiceResult.Fail("Thời lượng mỗi khung giờ phải từ 10 đến 60 phút.");

        if (await _repo.ScheduleHasActiveAppointmentsAsync(id, ct))
            return ServiceResult.Fail("Không thể sửa ca làm việc vì đã có lịch hẹn của người bệnh.");

        var conflict = await _repo.FindConflictingScheduleAsync(doctorId, roomId, workDate, startTime, endTime, id, ct);
        if (conflict is not null)
        {
            var reason = conflict.DoctorId == doctorId
                ? $"Bác sĩ {conflict.Doctor?.FullName} đã có ca {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm}."
                : $"Phòng {conflict.Room?.Code} đã có ca {conflict.StartTime:HH:mm}–{conflict.EndTime:HH:mm}.";
            return ServiceResult.Fail($"Xung đột lịch làm việc: {reason}");
        }

        await using var tx = await _uow.BeginTransactionAsync(ct);

        schedule.DoctorId = doctorId;
        schedule.RoomId = roomId;
        schedule.WorkDate = workDate;
        schedule.StartTime = startTime;
        schedule.EndTime = endTime;
        schedule.SlotMinutes = slotMinutes;

        const string changedMessage = "Khung giờ của ca vừa có người giữ hoặc đặt, không thể sửa. Vui lòng tải lại trang.";
        var slots = schedule.TimeSlots.ToList();
        var (removed, blocked) = await RemoveOutdatedSlotsAsync(schedule, slots, ct);
        if (!await _uow.TrySaveChangesAsync(ct))
            return ServiceResult.Fail(changedMessage);

        // Chỉ sinh lại khung khi ca đã từng có khung; ca chưa sinh khung vẫn chờ quản trị viên bấm "Sinh khung giờ".
        int created = 0;
        if (slots.Count > 0)
            (created, _) = await GenerateSlotsInternalAsync(schedule, ct);
        int kept = slots.Count - removed - blocked;
        int missing = Math.Max(0, SlotGrid(schedule).Count() - kept - created);

        await _audit.LogAsync(actorUserId, "WORKSCHEDULE_UPDATED", nameof(WorkSchedule), id.ToString(),
            $"{workDate:yyyy-MM-dd} {startTime:HH:mm}-{endTime:HH:mm};Removed={removed};Blocked={blocked};Created={created}", ct);
        if (!await _uow.TrySaveChangesAsync(ct))
            return ServiceResult.Fail(changedMessage);
        await tx.CommitAsync(ct);

        if (slots.Count == 0)
            return ServiceResult.Ok("Đã cập nhật lịch làm việc.");

        var message = $"Đã cập nhật lịch làm việc: bỏ {removed} khung giờ cũ, tạo {created} khung giờ mới.";
        if (blocked > 0)
            message += $" {blocked} khung cũ từng có lịch hẹn nên được khóa lại thay vì xóa.";
        if (missing > 0)
            message += $" {missing} khung không tạo được vì trùng giờ với khung đã có của bác sĩ hoặc phòng.";
        return ServiceResult.Ok(message);
    }

    /// <summary>
    /// Bỏ các khung không còn khớp với ca sau khi sửa. Khung khớp giữ nguyên; khung cũ chưa từng có lịch hẹn thì xóa.
    /// Khung từng có lịch hẹn (đã hủy, hết hạn) không xóa để giữ lịch sử: nếu cùng bác sĩ và giờ bắt đầu thì
    /// cập nhật phòng, giờ kết thúc để dùng tiếp, còn lại thì khóa.
    /// </summary>
    private async Task<(int Removed, int Blocked)> RemoveOutdatedSlotsAsync(WorkSchedule ws, IReadOnlyList<TimeSlot> slots, CancellationToken ct)
    {
        var grid = SlotGrid(ws).Select((g, index) => (g.StartUtc, g.EndUtc, Quota: QuotaAt(index))).ToDictionary(g => g.StartUtc);
        var otherRoomSlots = await _repo.GetExistingRoomSlotStartsAsync(
            ws.RoomId, _clock.FromVnTime(ws.WorkDate.ToDateTime(ws.StartTime)), _clock.FromVnTime(ws.WorkDate.ToDateTime(ws.EndTime)), ct);
        var used = await _repo.GetSlotIdsWithAppointmentsAsync(ws.Id, ct);
        var toRemove = new List<TimeSlot>();
        int blocked = 0;

        foreach (var slot in slots)
        {
            var inGrid = grid.TryGetValue(slot.StartAt, out var target) && slot.DoctorId == ws.DoctorId;
            if (inGrid && slot.EndAt == target.EndUtc && slot.RoomId == ws.RoomId)
            {
                slot.Quota = target.Quota; // vị trí của khung trong ca có thể đã đổi
                continue;
            }

            if (!used.Contains(slot.Id))
            {
                toRemove.Add(slot);
            }
            else if (inGrid && (slot.RoomId == ws.RoomId || !otherRoomSlots.Contains((ws.RoomId, slot.StartAt))))
            {
                slot.RoomId = ws.RoomId;
                slot.EndAt = target.EndUtc;
                slot.Quota = target.Quota;
            }
            else
            {
                slot.Status = SlotStatus.BLOCKED;
                blocked++;
            }
        }

        _repo.RemoveTimeSlots(toRemove);
        return (toRemove.Count, blocked);
    }

    /// <summary>Hạn ngạch theo thứ tự khung trong ca: cứ 10 khung thì OnlineQuotaPercent/10 khung đầu dành cho đặt trực tuyến.</summary>
    private SlotQuota QuotaAt(int index)
        => (index * 10) % 100 < Math.Clamp(_bookingOptions.OnlineQuotaPercent, 0, 100) ? SlotQuota.ONLINE : SlotQuota.SHARED;

    /// <summary>Các khung giờ (UTC) mà một ca làm việc phải có theo giờ bắt đầu, giờ kết thúc và thời lượng khung.</summary>
    private IEnumerable<(DateTime StartUtc, DateTime EndUtc)> SlotGrid(WorkSchedule ws)
    {
        var start = ws.WorkDate.ToDateTime(ws.StartTime);
        var end = ws.WorkDate.ToDateTime(ws.EndTime);
        for (var cur = start; cur.AddMinutes(ws.SlotMinutes) <= end; cur = cur.AddMinutes(ws.SlotMinutes))
            yield return (_clock.FromVnTime(cur), _clock.FromVnTime(cur.AddMinutes(ws.SlotMinutes)));
    }

    /// <summary>
    /// Hủy ca và khóa mọi khung giờ của ca. Lịch hẹn đã đặt trong ca do
    /// <see cref="HisSyncService.CancelWorkScheduleAsync"/> xử lý tiếp; giao diện quản trị gọi phương thức đó.
    /// </summary>
    public async Task<ServiceResult> CancelWorkScheduleAsync(int id, string? actorUserId, CancellationToken ct = default)
    {
        var schedule = await _repo.GetWorkScheduleByIdAsync(id, includeSlots: true, ct);
        if (schedule is null)
            return ServiceResult.Fail("Không tìm thấy lịch làm việc.");
        if (schedule.Status == WorkScheduleStatus.CANCELLED)
            return ServiceResult.Fail("Ca làm việc đã ở trạng thái hủy.");

        schedule.Status = WorkScheduleStatus.CANCELLED;
        int blockedCount = 0;
        foreach (var slot in schedule.TimeSlots)
        {
            if (slot.Status != SlotStatus.BLOCKED)
            {
                slot.Status = SlotStatus.BLOCKED;
                blockedCount++;
            }
        }

        var hasAppts = await _repo.ScheduleHasActiveAppointmentsAsync(id, ct);
        await _audit.LogAsync(actorUserId, "WORKSCHEDULE_CANCELLED", nameof(WorkSchedule), id.ToString(), $"BlockedSlots={blockedCount};HasAppts={hasAppts}", ct);
        if (!await _uow.TrySaveChangesAsync(ct))
            return ServiceResult.Fail("Khung giờ của ca vừa có người giữ hoặc đặt. Vui lòng tải lại trang rồi hủy ca lại.");

        return ServiceResult.Ok($"Đã hủy ca làm việc và khóa {blockedCount} khung giờ.");
    }

    public async Task<ServiceResult<(int Created, int Skipped)>> GenerateSlotsForScheduleAsync(int scheduleId, string? actorUserId, CancellationToken ct = default)
    {
        var schedule = await _repo.GetWorkScheduleByIdAsync(scheduleId, false, ct);
        if (schedule is null)
            return ServiceResult<(int, int)>.Fail("Không tìm thấy lịch làm việc.");
        if (schedule.Status != WorkScheduleStatus.ACTIVE)
            return ServiceResult<(int, int)>.Fail("Chỉ sinh khung giờ cho ca làm việc đang hoạt động.");

        var (created, skipped) = await GenerateSlotsInternalAsync(schedule, ct);
        if (created > 0)
        {
            await _audit.LogAsync(actorUserId, "SLOTS_GENERATED", nameof(WorkSchedule), scheduleId.ToString(), $"Created={created};Skipped={skipped}", ct);
            await _uow.SaveChangesAsync(ct);
        }

        return ServiceResult<(int, int)>.Ok((created, skipped), $"Đã tạo {created} khung giờ, bỏ qua {skipped} khung đã tồn tại.");
    }

    public async Task<ServiceResult<(int Created, int Skipped)>> GenerateSlotsForRangeAsync(DateOnly fromDate, DateOnly toDate, string? actorUserId, CancellationToken ct = default)
    {
        if (toDate < fromDate)
            return ServiceResult<(int, int)>.Fail("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        var schedules = await _repo.GetActiveSchedulesInRangeAsync(fromDate, toDate, ct);
        int totalCreated = 0, totalSkipped = 0;

        foreach (var ws in schedules)
        {
            var (c, s) = await GenerateSlotsInternalAsync(ws, ct);
            totalCreated += c;
            totalSkipped += s;
        }

        if (totalCreated > 0)
        {
            await _audit.LogAsync(actorUserId, "SLOTS_GENERATED_RANGE", nameof(WorkSchedule), null, $"{fromDate:yyyy-MM-dd}..{toDate:yyyy-MM-dd}: Created={totalCreated};Skipped={totalSkipped}", ct);
            await _uow.SaveChangesAsync(ct);
        }

        return ServiceResult<(int, int)>.Ok((totalCreated, totalSkipped), $"Đã tạo {totalCreated} khung giờ, bỏ qua {totalSkipped} khung đã tồn tại.");
    }

    private async Task<(int Created, int Skipped)> GenerateSlotsInternalAsync(WorkSchedule ws, CancellationToken ct)
    {
        var dayStartUtc = _clock.FromVnTime(ws.WorkDate.ToDateTime(ws.StartTime));
        var dayEndUtc = _clock.FromVnTime(ws.WorkDate.ToDateTime(ws.EndTime));

        var existingDoctorSlots = await _repo.GetExistingDoctorSlotStartsAsync(ws.DoctorId, dayStartUtc, dayEndUtc, ct);
        var existingRoomSlots = await _repo.GetExistingRoomSlotStartsAsync(ws.RoomId, dayStartUtc, dayEndUtc, ct);

        var newSlots = new List<TimeSlot>();
        int created = 0, skipped = 0, index = 0;

        var cur = ws.StartTime;
        while (cur.AddMinutes(ws.SlotMinutes) <= ws.EndTime)
        {
            var next = cur.AddMinutes(ws.SlotMinutes);
            var startUtc = _clock.FromVnTime(ws.WorkDate.ToDateTime(cur));
            var endUtc = _clock.FromVnTime(ws.WorkDate.ToDateTime(next));

            if (existingDoctorSlots.Contains((ws.DoctorId, startUtc)) || existingRoomSlots.Contains((ws.RoomId, startUtc)))
            {
                skipped++;
            }
            else
            {
                newSlots.Add(new TimeSlot
                {
                    WorkScheduleId = ws.Id,
                    DoctorId = ws.DoctorId,
                    RoomId = ws.RoomId,
                    StartAt = startUtc,
                    EndAt = endUtc,
                    Status = SlotStatus.AVAILABLE,
                    Quota = QuotaAt(index)
                });
                existingDoctorSlots.Add((ws.DoctorId, startUtc));
                existingRoomSlots.Add((ws.RoomId, startUtc));
                created++;
            }

            index++;
            cur = next;
        }

        if (newSlots.Count > 0)
            await _repo.AddTimeSlotsAsync(newSlots, ct);

        return (created, skipped);
    }

    public Task<IReadOnlyList<TimeSlot>> GetSlotsByScheduleIdAsync(int scheduleId, CancellationToken ct = default)
        => _repo.GetSlotsByScheduleIdAsync(scheduleId, ct);

    public async Task<ServiceResult> ToggleSlotBlockAsync(int slotId, bool block, string? actorUserId, CancellationToken ct = default)
    {
        var slot = await _repo.GetSlotByIdAsync(slotId, ct);
        if (slot is null)
            return ServiceResult.Fail("Không tìm thấy khung giờ.");

        if (block)
        {
            if (slot.Status == SlotStatus.BOOKED || slot.Status == SlotStatus.HELD)
                return ServiceResult.Fail("Khung giờ đang có người giữ hoặc đã đặt, không thể chặn trực tiếp tại đây.");
            slot.Status = SlotStatus.BLOCKED;
            await _audit.LogAsync(actorUserId, "SLOT_BLOCKED", nameof(TimeSlot), slotId.ToString(), null, ct);
            await _uow.SaveChangesAsync(ct);
            return ServiceResult.Ok("Đã chặn khung giờ.");
        }
        else
        {
            if (slot.Status != SlotStatus.BLOCKED)
                return ServiceResult.Fail("Chỉ có thể mở lại khung giờ đang bị chặn (BLOCKED).");

            var schedule = await _repo.GetWorkScheduleByIdAsync(slot.WorkScheduleId, false, ct);
            if (schedule is null || schedule.Status == WorkScheduleStatus.CANCELLED)
                return ServiceResult.Fail("Ca làm việc đã hủy, không thể mở lại khung giờ.");
            if (slot.DoctorId != schedule.DoctorId || slot.RoomId != schedule.RoomId || !SlotGrid(schedule).Contains((slot.StartAt, slot.EndAt)))
                return ServiceResult.Fail("Khung giờ này không còn thuộc ca làm việc sau khi sửa, không thể mở lại.");

            slot.Status = SlotStatus.AVAILABLE;
            await _audit.LogAsync(actorUserId, "SLOT_UNBLOCKED", nameof(TimeSlot), slotId.ToString(), null, ct);
            await _uow.SaveChangesAsync(ct);
            return ServiceResult.Ok("Đã mở lại khung giờ.");
        }
    }

    // ==================== TRA CỨU CÔNG KHAI (S01, S04–S06) ====================

    public Task<IReadOnlyList<Specialty>> GetPublicSpecialtiesAsync(string? search, CancellationToken ct = default)
        => CachedAsync($"catalog:specialties:public:{search?.Trim().ToLowerInvariant()}", () => _repo.GetActiveSpecialtiesWithDoctorsAsync(search, ct));

    public Task<IReadOnlyList<(Doctor Doctor, int AvailableCount)>> GetPublicDoctorsAsync(int? specialtyId, string? search, CancellationToken ct = default)
    {
        var fromUtc = _clock.UtcNow;
        var toUtc = fromUtc.AddDays(7);
        return _repo.GetActiveDoctorsWithSlotCountAsync(specialtyId, search, fromUtc, toUtc, ct);
    }

    public Task<HashSet<DateOnly>> GetDoctorScheduledDatesNext14DaysAsync(int doctorId, CancellationToken ct = default)
    {
        var today = _clock.VnToday;
        return _repo.GetDoctorScheduledDatesAsync(doctorId, today, today.AddDays(13), ct);
    }

    public Task<IReadOnlyList<TimeSlot>> GetDoctorSlotsForDateAsync(int doctorId, DateOnly dateVn, CancellationToken ct = default)
    {
        var fromUtc = _clock.FromVnTime(dateVn.ToDateTime(TimeOnly.MinValue));
        var toUtc = fromUtc.AddDays(1);
        return _repo.GetDoctorSlotsInRangeAsync(doctorId, fromUtc, toUtc, ct);
    }
}
