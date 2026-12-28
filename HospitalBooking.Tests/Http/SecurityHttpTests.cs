using System.Net;
using System.Text.RegularExpressions;
using HospitalBooking.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace HospitalBooking.Tests.Http;

/// <summary>H01, H07: kiểm tra HTTP trên ứng dụng thật, CSDL riêng cho lớp test.</summary>
public class SecurityHttpTests : IClassFixture<HttpFixture>
{
    private readonly HttpFixture _fx;

    public SecurityHttpTests(HttpFixture fx) => _fx = fx;

    [Fact]
    public async Task H01_Trang_yeu_cau_dang_nhap_chuyen_den_dang_nhap()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/Payment/History");

        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found);
        Assert.Contains("/Account/Login", response.Headers.Location?.ToString() ?? "");

        // Bấm giữ chỗ khi chưa đăng nhập: đăng nhập xong phải quay lại đúng trang chọn khung giờ
        var s = HttpSession.Anonymous(_fx);
        string page = "", slotsPath = "";
        for (int day = 1; day <= 13 && !page.Contains("name=\"slotId\""); day++)
        {
            slotsPath = $"/Catalog/Slots?doctorId=1&date={DateTime.UtcNow.AddHours(7).AddDays(day):yyyy-MM-dd}";
            page = await s.GetAsync(slotsPath);
        }
        var holdPath = Regex.Match(page, "action=\"(/Booking/Hold[^\"]*)\"").Groups[1].Value;
        var slotId = Regex.Match(page, "name=\"slotId\" value=\"(\\d+)\"").Groups[1].Value;
        var loginPath = (await s.PostAsync(slotsPath, holdPath, ("slotId", slotId))).Headers.Location!.PathAndQuery;
        var returnUrl = Regex.Match(await s.GetAsync(loginPath), "name=\"ReturnUrl\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
        var login = await s.PostAsync(loginPath, "/Account/Login", ("Email", "benhnhan1@demo.local"), ("Password", "Demo@12345"), ("RememberMe", "false"), ("ReturnUrl", returnUrl));
        var back = await s.Client.GetAsync(login.Headers.Location);
        Assert.Equal(slotsPath, back.Headers.Location?.ToString());
        Assert.Contains("Vui lòng chọn lại khung giờ", await s.GetAsync(slotsPath));
    }

    [Fact]
    public async Task H07_Callback_thanh_toan_khong_co_chu_ky_bi_tu_choi()
    {
        var client = _fx.Factory.CreateClient();
        using var content = new StringContent("{\"OrderCode\":\"X\"}", System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/Payment/Callback", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

public sealed class HttpFixture : IAsyncLifetime
{
    private readonly TestDatabase _db = new();
    public WebApplicationFactory<HospitalBooking.Web.Program> Factory { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Factory = new WebApplicationFactory<HospitalBooking.Web.Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Default", _db.ConnectionString);
            b.UseEnvironment("Development");
        });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        Factory.Dispose();
        await _db.DisposeAsync();
    }
}
