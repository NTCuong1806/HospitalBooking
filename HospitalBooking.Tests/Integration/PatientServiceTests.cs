using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Integration;

/// <summary>Kiểm thử PatientService: hồ sơ ban đầu, tìm kiếm, nhân viên tạo hồ sơ, mã hóa và che số CCCD.</summary>
public class PatientServiceTests : DbTestBase
{
    public PatientServiceTests(DbFixture fixture) : base(fixture) { }

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    private async Task<T> WithPatientsAsync<T>(Func<PatientService, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<PatientService>());
    }

    /// <summary>Thêm một tài khoản Identity tối thiểu (chỉ để thỏa khóa ngoại của hồ sơ; TestHost không đăng ký Identity).</summary>
    private async Task<string> CreateUserAsync()
    {
        var email = "p-" + Tag() + "@t.local";
        var user = new HospitalBooking.Web.Models.Entities.AppUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email, NormalizedUserName = email.ToUpperInvariant(),
            Email = email, NormalizedEmail = email.ToUpperInvariant(),
            FullName = "NB", IsActive = true, CreatedAt = Clock.UtcNow
        };
        await WithDbAsync(async db =>
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return user.Id;
    }

    private async Task WithPatientsAsync(Func<PatientService, Task> action)
    {
        await using var scope = Host.Scope();
        await action(scope.ServiceProvider.GetRequiredService<PatientService>());
    }

    [Fact]
    public async Task Tao_ho_so_ban_dau_mot_lan_va_tra_cuu_theo_tai_khoan()
    {
        var uid = await CreateUserAsync();
        await WithPatientsAsync(p => p.CreateInitialProfileAsync(uid, "  Nguyễn Văn A ", "0901234567", "a@t.local"));
        await WithPatientsAsync(p => p.CreateInitialProfileAsync(uid, "Trùng", "0901", "x@t.local")); // lần hai không tạo thêm

        var patient = await WithPatientsAsync(p => p.GetByUserIdAsync(uid));

        Assert.NotNull(patient);
        Assert.Equal("Nguyễn Văn A", patient!.FullName);
        Assert.Equal(Clock.UtcNow.AddHours(7).Date.AddYears(-25).Year, patient.DateOfBirth.Year);
        var found = await WithPatientsAsync(p => p.SearchPagedAsync(patient.FullName));
        Assert.Contains(found.Items, x => x.Id == patient.Id);
        Assert.NotNull(await WithPatientsAsync(p => p.GetByIdAsync(patient.Id)));
    }

    [Fact]
    public async Task Nhan_vien_tao_ho_so_ma_hoa_CCCD_va_che_so()
    {
        var name = "NB-" + Tag();
        var dob = new DateOnly(1985, 5, 20);

        var future = await WithPatientsAsync(p => p.CreateByStaffAsync(name, DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), Gender.M, "0900000000", null, null, null, "staff"));
        var created = await WithPatientsAsync(p => p.CreateByStaffAsync("  " + name + " ", dob, Gender.F, " 0912345678 ", "b@t.local", "012345678901", "BHYT-99", "staff"));

        Assert.False(future.Succeeded);
        Assert.Contains("tương lai", future.ErrorMessage);
        Assert.True(created.Succeeded, created.ErrorMessage);
        var p = created.Data!;
        Assert.Equal(name, p.FullName);
        Assert.NotEqual("012345678901", p.NationalIdEncrypted);      // đã mã hóa
        Assert.Equal("********8901", await MaskAsync(p));            // chỉ hiện 4 số cuối
    }

    private async Task<string> MaskAsync(HospitalBooking.Web.Models.Entities.Patient p)
        => await WithPatientsAsync(s => Task.FromResult(s.GetMaskedNationalId(p)));

    [Fact]
    public async Task Cap_nhat_ho_so_kiem_tra_ngay_sinh_va_giu_CCCD_cu_khi_de_trong()
    {
        var created = await WithPatientsAsync(p => p.CreateByStaffAsync("UP-" + Tag(), new DateOnly(1990, 1, 1), Gender.M, "0911111111", null, "098765432109", null, "staff"));
        var id = created.Data!.Id;
        var oldEncrypted = created.Data.NationalIdEncrypted;

        var missing = await WithPatientsAsync(p => p.UpdateProfileAsync(-1, "X", new DateOnly(1990, 1, 1), Gender.M, "0900", null, null, null, "staff"));
        var future = await WithPatientsAsync(p => p.UpdateProfileAsync(id, "X", DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), Gender.M, "0900", null, null, null, "staff"));
        var ok = await WithPatientsAsync(p => p.UpdateProfileAsync(id, "Đã sửa", new DateOnly(1991, 2, 2), Gender.F, " 0922222222 ", "c@t.local", "", "INS-7", "staff"));

        Assert.False(missing.Succeeded);
        Assert.False(future.Succeeded);
        Assert.True(ok.Succeeded, ok.ErrorMessage);
        var after = await WithPatientsAsync(p => p.GetByIdAsync(id));
        Assert.Equal("Đã sửa", after!.FullName);
        Assert.Equal(Gender.F, after.Gender);
        Assert.Equal("0922222222", after.Phone);
        Assert.Equal("INS-7", after.InsuranceNo);
        Assert.Equal(oldEncrypted, after.NationalIdEncrypted); // CCCD để trống thì giữ nguyên
    }

    [Fact]
    public async Task Nhan_vien_lien_ket_ma_ho_so_HIS_khong_trung_va_nguoi_benh_tu_sua_khong_lam_mat()
    {
        var his = "BN-" + Tag();
        var dob = new DateOnly(1990, 1, 1);
        var first = await WithPatientsAsync(p => p.CreateByStaffAsync("HIS1-" + Tag(), dob, Gender.F, "0912345678", null, null, null, "staff", " " + his + " "));
        var duplicate = await WithPatientsAsync(p => p.CreateByStaffAsync("HIS2-" + Tag(), dob, Gender.F, "0912345678", null, null, null, "staff", his));
        var second = await WithPatientsAsync(p => p.CreateByStaffAsync("HIS3-" + Tag(), dob, Gender.F, "0912345678", null, null, null, "staff"));

        Assert.True(first.Succeeded, first.ErrorMessage);
        Assert.Equal(his, first.Data!.HisPatientCode);
        Assert.False(duplicate.Succeeded);
        Assert.Null(second.Data!.HisPatientCode);

        Task<HospitalBooking.Web.Models.Common.ServiceResult> LinkAsync(int id, string? code)
            => WithPatientsAsync(p => p.UpdateByStaffAsync(id, "NB", dob, Gender.F, "0912345678", null, null, null, code, "staff"));
        Assert.False((await LinkAsync(second.Data.Id, his)).Succeeded);
        Assert.True((await LinkAsync(second.Data.Id, his + "X")).Succeeded);
        Assert.True((await LinkAsync(first.Data.Id, his)).Succeeded); // lưu lại mã của chính mình không bị coi là trùng

        Assert.True((await WithPatientsAsync(p => p.UpdateProfileAsync(first.Data.Id, "NB tự sửa", dob, Gender.F, "0912345678", null, null, null, "u"))).Succeeded);
        Assert.Equal(his, (await WithPatientsAsync(p => p.GetByIdAsync(first.Data.Id)))!.HisPatientCode);
        Assert.True((await LinkAsync(first.Data.Id, "")).Succeeded);
        Assert.Null((await WithPatientsAsync(p => p.GetByIdAsync(first.Data.Id)))!.HisPatientCode);
    }
}
