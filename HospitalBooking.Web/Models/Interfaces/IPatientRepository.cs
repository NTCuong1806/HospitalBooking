using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;

namespace HospitalBooking.Web.Models.Interfaces;

public interface IPatientRepository
{
    Task<Patient?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Patient?> GetByUserIdAsync(string userId, CancellationToken ct = default);
    Task<PagedResult<Patient>> SearchPagedAsync(string? search, int page, int pageSize, CancellationToken ct = default);
    Task<bool> HisPatientCodeExistsAsync(string hisCode, int? excludeId = null, CancellationToken ct = default);
    /// <summary>Số điện thoại đã thuộc một tài khoản (hồ sơ do quầy lập, chưa có tài khoản, không tính).</summary>
    Task<bool> PhoneHasAccountAsync(string phone, CancellationToken ct = default);
    Task AddAsync(Patient patient, CancellationToken ct = default);
}
