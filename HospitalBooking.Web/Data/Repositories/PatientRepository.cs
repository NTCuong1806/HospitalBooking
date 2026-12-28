using HospitalBooking.Web.Models.Common;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Repositories;

public class PatientRepository : IPatientRepository
{
    private readonly BookingDbContext _db;

    public PatientRepository(BookingDbContext db) => _db = db;

    public Task<Patient?> GetByIdAsync(int id, CancellationToken ct = default)
        => _db.Patients.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Patient?> GetByUserIdAsync(string userId, CancellationToken ct = default)
        => _db.Patients.FirstOrDefaultAsync(p => p.UserId == userId, ct);

    public async Task<PagedResult<Patient>> SearchPagedAsync(string? search, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Patients.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p =>
                p.FullName.Contains(term) ||
                p.Phone.Contains(term) ||
                (p.InsuranceNo != null && p.InsuranceNo.Contains(term)) ||
                (p.HisPatientCode != null && p.HisPatientCode.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(p => p.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Patient> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public Task<bool> HisPatientCodeExistsAsync(string hisCode, int? excludeId = null, CancellationToken ct = default)
        => _db.Patients.AnyAsync(p => p.HisPatientCode == hisCode && (!excludeId.HasValue || p.Id != excludeId.Value), ct);

    public async Task<bool> PhoneHasAccountAsync(string phone, CancellationToken ct = default)
        => await _db.Users.AnyAsync(u => u.PhoneNumber == phone, ct)
           || await _db.Patients.AnyAsync(p => p.UserId != null && p.Phone == phone, ct);

    public Task AddAsync(Patient patient, CancellationToken ct = default)
    {
        _db.Patients.Add(patient);
        return Task.CompletedTask;
    }
}
