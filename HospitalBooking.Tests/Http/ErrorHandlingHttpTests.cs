using System.Net;
using HospitalBooking.Web.Infrastructure;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace HospitalBooking.Tests.Http;

/// <summary>H08: lỗi bất ngờ trả trang thân thiện, không lộ stack trace hay thông tin nội bộ.</summary>
public class ErrorHandlingHttpTests : IClassFixture<FaultHttpFixture>
{
    private readonly FaultHttpFixture _fx;

    public ErrorHandlingHttpTests(FaultHttpFixture fx) => _fx = fx;

    [Fact]
    public async Task H08_Id_khong_ton_tai_tra_trang_loi_than_thien_khong_lo_stack_trace()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await LoginAsync(client, "benhnhan2@demo.local", "Demo@12345"); // trang này yêu cầu đăng nhập

        var response = await client.GetAsync("/Payment/Result?order=KHONG-TON-TAI-999");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Không tìm thấy", body);
        AssertNoLeak(body);
    }

    [Fact]
    public async Task H08b_Loi_bat_ngo_trong_he_thong_tra_trang_500_co_ma_tra_cuu_va_khong_lo_chi_tiet()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        _fx.Fault.Enabled = true;
        try
        {
            var response = await client.GetAsync("/Catalog/Slots?doctorId=1"); // trang này đọc đồng hồ
            var body = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Contains("Mã tra cứu", body);
            AssertNoLeak(body);
        }
        finally
        {
            _fx.Fault.Enabled = false;
        }
    }

    private static async Task LoginAsync(HttpClient c, string email, string password)
    {
        var html = await c.GetStringAsync("/Account/Login");
        var m = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!m.Success) m = System.Text.RegularExpressions.Regex.Match(html, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        await c.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = m.Groups[1].Value,
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = "false"
        }));
    }

    private static void AssertNoLeak(string body)
    {
        Assert.DoesNotContain("   at ", body);                 // dấu hiệu stack trace
        Assert.DoesNotContain("Exception", body);             // tên lớp ngoại lệ
        Assert.DoesNotContain("HospitalBooking.Web.", body);  // tên lớp/namespace nội bộ
        Assert.DoesNotContain("Lỗi giả lập (H08)", body);     // thông điệp gốc của lỗi
    }
}

/// <summary>Công tắc gây lỗi, riêng cho từng factory để không ảnh hưởng lớp test khác.</summary>
public sealed class FaultSwitch
{
    public bool Enabled { get; set; }
}

/// <summary>Đồng hồ ném lỗi khi công tắc bật; dùng để làm một trang bất kỳ gặp lỗi bất ngờ.</summary>
public sealed class FaultingClock(FaultSwitch fault, IClock inner) : IClock
{
    public DateTime UtcNow => fault.Enabled ? throw new InvalidOperationException("Lỗi giả lập (H08)") : inner.UtcNow;
}

public sealed class FaultHttpFixture : IAsyncLifetime
{
    private readonly Infrastructure.TestDatabase _db = new();
    public FaultSwitch Fault { get; } = new();
    public WebApplicationFactory<HospitalBooking.Web.Program> Factory { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Factory = new WebApplicationFactory<HospitalBooking.Web.Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Default", _db.ConnectionString);
            b.UseEnvironment("Development");
            b.ConfigureTestServices(s =>
            {
                s.AddSingleton(Fault);
                s.AddSingleton<IClock>(sp => new FaultingClock(sp.GetRequiredService<FaultSwitch>(), new SystemClock()));
            });
        });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        Factory.Dispose();
        await _db.DisposeAsync();
    }
}
