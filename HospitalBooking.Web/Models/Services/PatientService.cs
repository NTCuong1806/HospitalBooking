using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;

namespace HospitalBooking.Web.Models.Services;

public class PatientService
{
    public const string IncompleteProfileMessage = "Vui lòng hoàn thiện hồ sơ người bệnh (họ tên, ngày sinh, giới tính, số điện thoại) trước khi đặt lịch.";

    private readonly IPatientRepository _patients;
    private readonly IUnitOfWork _uow;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;
    private readonly ISensitiveDataProtector _protector;

    public PatientService(
        IPatientRepository patients,
        IUnitOfWork uow,
        IAuditLog audit,
        IClock clock,
        ISensitiveDataProtector protector)
    {
        _patients = patients;
        _uow = uow;
        _audit = audit;
        _clock = clock;
        _protector = protector;
    }

    /// <summary>Tạo hồ sơ khi đăng ký; ngày sinh và giới tính chỉ là giá trị tạm nên hồ sơ còn ở trạng thái chưa hoàn thiện.</summary>
    public async Task CreateInitialProfileAsync(string userId, string fullName, string phone, string email, CancellationToken ct = default)
    {
        var existing = await _patients.GetByUserIdAsync(userId, ct);
        if (existing is not null)
            return;

        await _patients.AddAsync(new Patient
        {
            UserId = userId,
            FullName = fullName.Trim(),
            Phone = phone.Trim(),
            Email = email.Trim(),
            DateOfBirth = _clock.VnToday.AddYears(-25),
            Gender = Gender.O,
            IsProfileComplete = false
        }, ct);
        await _uow.SaveChangesAsync(ct);
    }

    public Task<bool> PhoneHasAccountAsync(string phone, CancellationToken ct = default)
        => _patients.PhoneHasAccountAsync(phone.Trim(), ct);

    public Task<Patient?> GetByUserIdAsync(string userId, CancellationToken ct = default)
        => _patients.GetByUserIdAsync(userId, ct);

    public Task<Patient?> GetByIdAsync(int id, CancellationToken ct = default)
        => _patients.GetByIdAsync(id, ct);

    public Task<PagedResult<Patient>> SearchPagedAsync(string? search, int page = 1, int pageSize = 10, CancellationToken ct = default)
        => _patients.SearchPagedAsync(search, Math.Max(1, page), pageSize, ct);

    public string GetMaskedNationalId(Patient patient)
    {
        var plain = _protector.Unprotect(patient.NationalIdEncrypted);
        return _protector.Mask(plain);
    }

    public async Task<ServiceResult<Patient>> CreateByStaffAsync(
        string fullName, DateOnly dob, Gender gender, string phone, string? email, string? nationalId, string? insuranceNo,
        string actorUserId, string? hisPatientCode = null, CancellationToken ct = default)
    {
        if (dob > _clock.VnToday)
            return ServiceResult<Patient>.Fail("Ngày sinh không được ở tương lai.");

        var cleanHis = NormalizeHisCode(hisPatientCode);
        if (cleanHis is not null && await _patients.HisPatientCodeExistsAsync(cleanHis, null, ct))
            return ServiceResult<Patient>.Fail(DuplicateHisMessage(cleanHis));

        var patient = new Patient
        {
            FullName = fullName.Trim(),
            DateOfBirth = dob,
            Gender = gender,
            Phone = phone.Trim(),
            Email = email?.Trim(),
            NationalIdEncrypted = _protector.Protect(nationalId),
            InsuranceNo = insuranceNo?.Trim(),
            HisPatientCode = cleanHis
        };

        await _patients.AddAsync(patient, ct);
        if (!await _uow.TrySaveChangesAsync(ct))
            return ServiceResult<Patient>.Fail("Không lưu được hồ sơ do trùng dữ liệu với hồ sơ khác, vui lòng kiểm tra mã hồ sơ HIS.");
        await _audit.LogAsync(actorUserId, "PATIENT_CREATED_BY_STAFF", nameof(Patient), patient.Id.ToString(), patient.FullName, ct);
        await _uow.SaveChangesAsync(ct);

        return ServiceResult<Patient>.Ok(patient, "Đã tạo hồ sơ người bệnh mới.");
    }

    /// <summary>Người bệnh tự sửa hồ sơ; không đụng tới mã hồ sơ HIS.</summary>
    public Task<ServiceResult> UpdateProfileAsync(
        int patientId, string fullName, DateOnly dob, Gender gender, string phone, string? email, string? nationalId, string? insuranceNo,
        string actorUserId, CancellationToken ct = default)
        => UpdateAsync(patientId, fullName, dob, gender, phone, email, nationalId, insuranceNo, null, actorUserId, ct);

    /// <summary>Nhân viên sửa hồ sơ tại quầy, kèm liên kết (hoặc gỡ liên kết) với hồ sơ bệnh án trên HIS.</summary>
    public async Task<ServiceResult> UpdateByStaffAsync(
        int patientId, string fullName, DateOnly dob, Gender gender, string phone, string? email, string? nationalId, string? insuranceNo,
        string? hisPatientCode, string actorUserId, CancellationToken ct = default)
    {
        var cleanHis = NormalizeHisCode(hisPatientCode);
        if (cleanHis is not null && await _patients.HisPatientCodeExistsAsync(cleanHis, patientId, ct))
            return ServiceResult.Fail(DuplicateHisMessage(cleanHis));

        return await UpdateAsync(patientId, fullName, dob, gender, phone, email, nationalId, insuranceNo, p =>
        {
            var changed = p.HisPatientCode != cleanHis;
            p.HisPatientCode = cleanHis;
            return changed ? $"HisPatientCode={cleanHis ?? "(gỡ)"}" : null;
        }, actorUserId, ct);
    }

    private static string? NormalizeHisCode(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim();

    private static string DuplicateHisMessage(string code) => $"Mã hồ sơ HIS \"{code}\" đã liên kết với người bệnh khác.";

    private async Task<ServiceResult> UpdateAsync(
        int patientId, string fullName, DateOnly dob, Gender gender, string phone, string? email, string? nationalId, string? insuranceNo,
        Func<Patient, string?>? linkHis, string actorUserId, CancellationToken ct)
    {
        if (dob > _clock.VnToday)
            return ServiceResult.Fail("Ngày sinh không được ở tương lai.");

        var patient = await _patients.GetByIdAsync(patientId, ct);
        if (patient is null)
            return ServiceResult.Fail("Không tìm thấy hồ sơ người bệnh.");

        patient.FullName = fullName.Trim();
        patient.DateOfBirth = dob;
        patient.Gender = gender;
        patient.Phone = phone.Trim();
        patient.IsProfileComplete = true;
        patient.Email = email?.Trim();
        if (!string.IsNullOrWhiteSpace(nationalId))
            patient.NationalIdEncrypted = _protector.Protect(nationalId);
        patient.InsuranceNo = insuranceNo?.Trim();
        var hisChange = linkHis?.Invoke(patient);
        if (hisChange is not null)
            await _audit.LogAsync(actorUserId, "PATIENT_HIS_LINKED", nameof(Patient), patientId.ToString(), hisChange, ct);

        await _audit.LogAsync(actorUserId, "PATIENT_UPDATED", nameof(Patient), patientId.ToString(), patient.FullName, ct);
        if (!await _uow.TrySaveChangesAsync(ct))
            return ServiceResult.Fail("Không lưu được hồ sơ do trùng dữ liệu với hồ sơ khác, vui lòng thử lại.");
        return ServiceResult.Ok("Đã cập nhật hồ sơ người bệnh.");
    }
}
