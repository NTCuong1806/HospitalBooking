using System.Net;
using System.Text.RegularExpressions;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Http;

/// <summary>H02–H06: phân quyền, chống giả mạo, khóa đăng nhập, kiểm tra dữ liệu đầu vào. Dùng dữ liệu seed sẵn.</summary>
public class AuthorizationHttpTests : IClassFixture<HttpFixture>
{
    private const string Password = "Demo@12345";
    private readonly HttpFixture _fx;

    public AuthorizationHttpTests(HttpFixture fx) => _fx = fx;

    private static async Task<string> TokenAsync(HttpClient c, string path)
    {
        var html = await c.GetStringAsync(path);
        var m = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!m.Success) m = Regex.Match(html, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        Assert.True(m.Success, "Không tìm thấy token chống giả mạo.");
        return m.Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient c, string email, string password)
    {
        var token = await TokenAsync(c, "/Account/Login");
        return await c.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = "false"
        }));
    }

    private async Task<T> WithUsersAsync<T>(Func<UserManager<AppUser>, BookingDbContext, Task<T>> action)
    {
        using var scope = _fx.Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), scope.ServiceProvider.GetRequiredService<BookingDbContext>());
    }

    [Fact]
    public async Task H02_Benh_nhan_A_khong_mo_duoc_lich_hen_cua_benh_nhan_B()
    {
        var (foreignCode, _) = await WithUsersAsync(async (um, db) =>
        {
            var a = await um.FindByEmailAsync("benhnhan1@demo.local");
            var appt = await db.Appointments.AsNoTracking().Include(x => x.Patient)
                .Where(x => x.Patient!.UserId != null && x.Patient.UserId != a!.Id).FirstAsync();
            return (appt.Code, a!.Id);
        });

        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await LoginAsync(client, "benhnhan1@demo.local", Password);

        var response = await client.GetAsync("/Appointment/Details?code=" + Uri.EscapeDataString(foreignCode));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task H03_Benh_nhan_khong_truy_cap_duoc_chuc_nang_quan_tri()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await LoginAsync(client, "benhnhan1@demo.local", Password);

        var response = await client.GetAsync("/Admin/Specialties");

        var denied = response.StatusCode == HttpStatusCode.Forbidden
                     || (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found
                         && (response.Headers.Location?.ToString() ?? "").Contains("AccessDenied"));
        Assert.True(denied, $"Mã trả về {(int)response.StatusCode} thay vì 403 hoặc chuyển tới AccessDenied.");
    }

    [Fact]
    public async Task H04_POST_thieu_token_chong_gia_mao_bi_tu_choi_400()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.GetAsync("/Account/Login"); // lấy cookie chống giả mạo, nhưng không gửi token trong form

        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "benhnhan1@demo.local",
            ["Password"] = Password,
            ["RememberMe"] = "false"
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task H05_Dang_nhap_sai_5_lan_thi_tai_khoan_bi_khoa_tam()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        for (int i = 0; i < 5; i++)
        {
            var r = await LoginAsync(client, "benhnhan5@demo.local", "Sai@123456");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode); // quay lại form đăng nhập
        }

        var locked = await LoginAsync(client, "benhnhan5@demo.local", Password);

        Assert.Equal(HttpStatusCode.OK, locked.StatusCode); // đúng mật khẩu nhưng vẫn không vào được
        var lockEnd = await WithUsersAsync(async (um, _) => (await um.FindByEmailAsync("benhnhan5@demo.local"))!.LockoutEnd);
        Assert.NotNull(lockEnd);
        Assert.True(lockEnd > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task H06_Form_dang_ky_sai_du_lieu_tra_lai_loi_va_khong_ghi_CSDL()
    {
        var before = await WithUsersAsync((um, _) => Task.FromResult(um.Users.Count()));
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var token = await TokenAsync(client, "/Account/Register");

        var response = await client.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "",
            ["Email"] = "khong-hop-le",
            ["Phone"] = "abc",
            ["Password"] = "123",
            ["ConfirmPassword"] = "456"
        }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("text-danger", body);
        var after = await WithUsersAsync((um, _) => Task.FromResult(um.Users.Count()));
        Assert.Equal(before, after);
    }
}
