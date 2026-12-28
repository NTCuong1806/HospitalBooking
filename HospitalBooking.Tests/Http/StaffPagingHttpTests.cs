using System.Net;
using System.Text.RegularExpressions;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Http;

/// <summary>H09: nhân viên chuyển trang danh sách lịch hẹn mà không mất bộ lọc.</summary>
public class StaffPagingHttpTests : IClassFixture<HttpFixture>
{
    private readonly HttpFixture _fx;

    public StaffPagingHttpTests(HttpFixture fx) => _fx = fx;

    [Fact]
    public async Task H09_Danh_sach_lich_hen_co_nut_Truoc_Sau_giu_bo_loc()
    {
        var client = _fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var login = await client.GetStringAsync("/Account/Login");
        var token = Regex.Match(login, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var signedIn = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Email"] = "letan@demo.local", ["Password"] = "Demo@12345", ["RememberMe"] = "false"
        }));
        Assert.Equal(HttpStatusCode.Found, signedIn.StatusCode);

        // 12 lịch hẹn cùng một người bệnh: trang 1 có 10 dòng, trang 2 có 2 dòng
        string phone;
        using (var scope = _fx.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<IClock>();
            // Neo vào 8 giờ sáng (giờ Việt Nam) để ca khám không vắt qua nửa đêm khi chạy test vào buổi tối
            var nowVn = clock.ToVnTime(clock.UtcNow);
            var toMorning = nowVn.Date.AddDays(20).AddHours(8) - nowVn;
            var f = await TestData.CreateAsync(db, clock, toMorning);
            var patient = (await db.Patients.FindAsync(f.PatientId))!;
            phone = patient.Phone = "0888" + Random.Shared.Next(100000, 999999);
            for (int i = 0; i < 12; i++)
            {
                var slot = await TestData.AddSlotAsync(db, clock, f, toMorning + TimeSpan.FromMinutes(20 * (i + 1)));
                await TestData.CreateConfirmedOnSlotAsync(db, clock, slot, f.PatientId, "patient-user");
            }
        }

        var first = WebUtility.HtmlDecode(await client.GetStringAsync($"/Staff/Appointments?search={phone}&status=CONFIRMED"));
        var next = Regex.Match(first, "href=\"([^\"]+)\"[^>]*>Sau</a>").Groups[1].Value;
        Assert.Contains("search=" + phone, next);
        Assert.Contains("status=CONFIRMED", next);
        Assert.DoesNotContain(">Trước</a>", first);
        Assert.Equal(10, Regex.Matches(first, "AppointmentDetails\\?code=").Count);

        var second = WebUtility.HtmlDecode(await client.GetStringAsync(next));
        Assert.Equal(2, Regex.Matches(second, "AppointmentDetails\\?code=").Count);
        Assert.Contains(">Trước</a>", second);
        Assert.DoesNotContain(">Sau</a>", second);
    }
}
