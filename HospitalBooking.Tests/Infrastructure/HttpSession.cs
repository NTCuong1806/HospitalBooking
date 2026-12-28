using System.Net;
using System.Text.RegularExpressions;
using HospitalBooking.Tests.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>Phiên trình duyệt tối thiểu cho test HTTP: giữ cookie, tự gửi token chống giả mạo.</summary>
public sealed class HttpSession
{
    private HttpSession(HttpClient client) => Client = client;

    public HttpClient Client { get; }

    public static HttpSession Anonymous(HttpFixture fx)
        => new(fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }));

    public static async Task<HttpSession> LoginAsync(HttpFixture fx, string email)
    {
        var session = Anonymous(fx);
        await session.LoginAsync(email);
        return session;
    }

    public async Task LoginAsync(string email)
    {
        var response = await PostAsync("/Account/Login", "/Account/Login", ("Email", email), ("Password", "Demo@12345"), ("RememberMe", "false"));
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
    }

    public async Task<string> GetAsync(string path) => WebUtility.HtmlDecode(await Client.GetStringAsync(path));

    /// <summary>Lấy token từ biểu mẫu ở <paramref name="formPage"/> rồi gửi POST.</summary>
    public async Task<HttpResponseMessage> PostAsync(string formPage, string path, params (string Key, string Value)[] fields)
    {
        var html = await Client.GetStringAsync(formPage);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(token.Success, "Không tìm thấy token chống giả mạo ở " + formPage);
        var body = fields.Select(f => KeyValuePair.Create(f.Key, f.Value))
            .Append(KeyValuePair.Create("__RequestVerificationToken", token.Groups[1].Value));
        return await Client.PostAsync(path, new FormUrlEncodedContent(body));
    }

    public static async Task<string> ReadAsync(HttpResponseMessage response)
        => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
}
