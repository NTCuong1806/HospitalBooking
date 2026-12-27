using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using NBomber.Contracts;
using NBomber.CSharp;
using Xunit;
using Xunit.Abstractions;

namespace HospitalBooking.Tests.Performance;

/// <summary>
/// P01–P04 (Demo_Guide/08_Kiem_thu.md, mục 3.6). Chạy riêng, KHÔNG nằm trong `dotnet test` thường:
///   dotnet test HospitalBooking.Tests --filter "Category=Performance"
/// Cần ứng dụng đang chạy tại PERF_BASE_URL (mặc định http://localhost:5171) và CSDL đã có dữ liệu seed.
/// Kết quả đo trên máy cá nhân chỉ để tham khảo; báo cáo phải ghi rõ cấu hình máy và kích thước dữ liệu.
/// </summary>
public class PerformanceTests
{
    private static readonly string BaseUrl = Environment.GetEnvironmentVariable("PERF_BASE_URL") ?? "http://localhost:5171";
    private const int DoctorCount = 25;
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output) => _output = output;

    private static string TomorrowVn()
    {
        var d = DateTime.UtcNow.AddHours(7).Date.AddDays(1);
        if (d.DayOfWeek == DayOfWeek.Sunday) d = d.AddDays(1); // lịch seed bỏ Chủ nhật
        return d.ToString("yyyy-MM-dd");
    }

    private static HttpClient NewClient(CookieContainer jar) => new(new HttpClientHandler
    {
        CookieContainer = jar,
        UseCookies = true,
        AllowAutoRedirect = false
    })
    {
        BaseAddress = new Uri(BaseUrl),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static string Token(string html)
    {
        var m = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!m.Success) m = Regex.Match(html, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        return m.Success ? m.Groups[1].Value : throw new InvalidOperationException("Không có token.");
    }

    private static void AssertApp()
    {
        using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            var r = probe.GetAsync(BaseUrl + "/").GetAwaiter().GetResult();
            Assert.True(r.IsSuccessStatusCode, $"Ứng dụng tại {BaseUrl} trả mã {(int)r.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException($"Chưa chạy ứng dụng tại {BaseUrl}. Hãy chạy HospitalBooking.Web trước.", ex);
        }
    }

    private static NBomber.Contracts.Stats.NodeStats Run(ScenarioProps scenario)
        => NBomberRunner.RegisterScenarios(scenario)
            .WithReportFolder(Path.Combine(AppContext.BaseDirectory, "perf-results"))
            .Run();

    private static (double P95Ms, long Ok, long Fail) Summarize(NBomber.Contracts.Stats.NodeStats stats)
    {
        var s = stats.ScenarioStats.Single();
        return (s.Ok.Latency.Percent95, s.AllOkCount, s.AllFailCount);
    }

    /// <summary>Mỗi lượt đặt dùng một tài khoản riêng để không vướng kiểm tra trùng lịch của cùng người bệnh.</summary>
    private static ConcurrentQueue<HttpClient> RegisterPatients(int accounts)
    {
        var sessions = new ConcurrentQueue<HttpClient>();
        for (int i = 0; i < accounts; i++)
        {
            var c = NewClient(new CookieContainer());
            var form = c.GetStringAsync("/Account/Register").GetAwaiter().GetResult();
            var resp = c.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(form),
                ["FullName"] = "NB Hieu Nang " + i,
                ["Email"] = $"perf{Guid.NewGuid():N}@perf.local",
                ["Phone"] = "0912" + (100000 + i).ToString("D6"),
                ["Password"] = "Demo@12345",
                ["ConfirmPassword"] = "Demo@12345"
            })).GetAwaiter().GetResult();
            Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
            sessions.Enqueue(c);
        }
        return sessions;
    }

    /// <summary>
    /// Ngày gần nhất mà các bác sĩ được đo còn đủ khung trống. Chạy lại P02, P04 nhiều lần trên cùng CSDL sẽ dùng hết
    /// khung của ngày mai, nên phải tìm trước khi đo để lượt đặt không lỗi vì hết khung.
    /// </summary>
    private static string OpenDateVn(int neededSlots)
    {
        using var client = NewClient(new CookieContainer());
        for (int day = 1; day <= 13; day++)
        {
            var date = DateTime.UtcNow.AddHours(7).Date.AddDays(day).ToString("yyyy-MM-dd");
            int free = 0;
            for (int doctorId = 1; doctorId <= DoctorCount && free < neededSlots; doctorId++)
                free += Regex.Matches(client.GetStringAsync($"/Catalog/Slots?doctorId={doctorId}&date={date}").GetAwaiter().GetResult(), "name=\"slotId\"").Count;
            if (free >= neededSlots) return date;
        }
        throw new InvalidOperationException($"Không còn ngày nào có {neededSlots} khung trống, hãy tạo lại CSDL đo.");
    }

    /// <summary>Tìm khung còn trống (xoay vòng bác sĩ theo số lượt) rồi giữ chỗ; trả về địa chỉ trang xác nhận, null nếu không được.</summary>
    private static async Task<string?> HoldFreeSlotAsync(HttpClient c, long invocation, string date)
    {
        for (int k = 0; k < DoctorCount; k++)
        {
            var doctorId = ((invocation + k) % DoctorCount) + 1;
            var page = await c.GetStringAsync($"/Catalog/Slots?doctorId={doctorId}&date={date}");
            var slot = Regex.Match(page, "name=\"slotId\" value=\"(\\d+)\"");
            if (!slot.Success) continue;

            var hold = await c.PostAsync("/Booking/Hold", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(page),
                ["slotId"] = slot.Groups[1].Value
            }));
            return hold.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found ? hold.Headers.Location?.ToString() : null;
        }
        return null;
    }

    private static string Field(string html, string name)
        => WebUtility.HtmlDecode(Regex.Match(html, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value);

    [Fact]
    [Trait("Category", "Performance")]
    public void P01_Tra_cuu_lich_trong_10_yeu_cau_moi_giay_trong_60_giay()
    {
        AssertApp();
        var client = NewClient(new CookieContainer());
        var date = TomorrowVn();

        var scenario = Scenario.Create("P01_tra_cuu_lich_trong", async ctx =>
        {
            var r = await client.GetAsync($"/Catalog/Slots?doctorId={(ctx.InvocationNumber % DoctorCount) + 1}&date={date}");
            return r.IsSuccessStatusCode ? Response.Ok() : Response.Fail();
        })
        .WithLoadSimulations(Simulation.Inject(rate: 10, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromSeconds(60)));

        var (p95, ok, fail) = Summarize(Run(scenario));
        var errorRate = (double)fail / Math.Max(1, ok + fail);

        Assert.True(p95 < 1500, $"P95 = {p95} ms, vượt 1.500 ms.");
        Assert.True(errorRate < 0.01, $"Tỷ lệ lỗi = {errorRate:P2}, vượt 1%.");
    }

    [Fact]
    [Trait("Category", "Performance")]
    public void P02_Dat_lich_1_yeu_cau_moi_giay_trong_60_giay()
    {
        AssertApp();
        var date = OpenDateVn(neededSlots: 90);

        var sessions = RegisterPatients(70);

        var scenario = Scenario.Create("P02_dat_lich", async ctx =>
        {
            if (!sessions.TryDequeue(out var c)) return Response.Fail();
            var hold = await HoldFreeSlotAsync(c, ctx.InvocationNumber, date);
            return hold is not null ? Response.Ok() : Response.Fail();
        })
        .WithLoadSimulations(Simulation.Inject(rate: 1, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromSeconds(60)));

        var (p95, ok, fail) = Summarize(Run(scenario));
        var errorRate = (double)fail / Math.Max(1, ok + fail);

        Assert.True(p95 < 3000, $"P95 = {p95} ms, vượt 3.000 ms.");
        Assert.True(errorRate < 0.01, $"Tỷ lệ lỗi = {errorRate:P2}, vượt 1%.");
    }

    [Fact]
    [Trait("Category", "Performance")]
    public void P03_Tra_cuu_o_tai_gap_doi_20_yeu_cau_moi_giay_chi_ghi_nhan()
    {
        AssertApp();
        var client = NewClient(new CookieContainer());
        var date = TomorrowVn();

        var scenario = Scenario.Create("P03_tra_cuu_tai_gap_doi", async ctx =>
        {
            var r = await client.GetAsync($"/Catalog/Slots?doctorId={(ctx.InvocationNumber % DoctorCount) + 1}&date={date}");
            return r.IsSuccessStatusCode ? Response.Ok() : Response.Fail();
        })
        .WithLoadSimulations(Simulation.Inject(rate: 20, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromSeconds(60)));

        var (p95, ok, fail) = Summarize(Run(scenario));
        // Không có ngưỡng đạt/không đạt: chỉ ghi nhận P95 và tỷ lệ lỗi để nhận xét trong báo cáo.
        Assert.True(ok + fail > 0, "Không có yêu cầu nào được gửi.");
        Assert.True(p95 >= 0);
    }

    /// <summary>
    /// P04 đo cả đường đặt lịch: giữ chỗ, xác nhận, tạo thanh toán, cổng gọi lại, trang kết quả đã xác nhận.
    /// Sau đó đọc OutboxMessages để tính thời gian từ lúc xác nhận tới lúc SMS xác nhận được gửi.
    /// Cần PERF_CONNECTION nếu CSDL của ứng dụng không phải LocalDB mặc định.
    /// </summary>
    [Fact]
    [Trait("Category", "Performance")]
    public void P04_Dat_lich_thanh_toan_va_nhan_SMS_xac_nhan_1_luot_moi_giay_trong_60_giay()
    {
        AssertApp();
        var date = OpenDateVn(neededSlots: 90);
        var sessions = RegisterPatients(70);
        var startedAt = DateTime.UtcNow;

        var scenario = Scenario.Create("P04_dat_lich_den_xac_nhan", async ctx =>
        {
            if (!sessions.TryDequeue(out var c)) return Response.Fail();
            var confirmUrl = await HoldFreeSlotAsync(c, ctx.InvocationNumber, date);
            if (confirmUrl is null) return Response.Fail();

            var confirm = await c.GetStringAsync(confirmUrl);
            var proceed = await c.PostAsync("/Booking/ProceedToPayment", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(confirm),
                ["Code"] = Field(confirm, "Code"),
                ["Reason"] = "Do hieu nang"
            }));
            var pay = await c.GetAsync(proceed.Headers.Location);
            var gateway = await c.GetStringAsync(pay.Headers.Location);
            var paid = await c.PostAsync("/MockGateway/SimulateAction", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(gateway),
                ["orderCode"] = Field(gateway, "orderCode"),
                ["amount"] = Field(gateway, "amount"),
                ["returnUrl"] = Field(gateway, "returnUrl"),
                ["actionType"] = "SUCCESS"
            }));
            var result = await c.GetStringAsync(paid.Headers.Location);
            return result.Contains("Đặt lịch và thanh toán thành công") ? Response.Ok() : Response.Fail();
        })
        .WithLoadSimulations(Simulation.Inject(rate: 1, interval: TimeSpan.FromSeconds(1), during: TimeSpan.FromSeconds(60)));

        var (p95, ok, fail) = Summarize(Run(scenario));
        Thread.Sleep(TimeSpan.FromSeconds(10)); // chờ OutboxDispatcher gửi các tin cuối
        var (sent, waiting, avgSms, maxSms) = ReadConfirmationSms(startedAt);
        _output.WriteLine($"Đặt lịch đến xác nhận: {ok} đạt, {fail} lỗi, P95 = {p95} ms. SMS xác nhận: {sent} đã gửi, {waiting} đang chờ, trung bình {avgSms:F1} s, chậm nhất {maxSms:F1} s.");

        Assert.Equal(0, fail);
        Assert.True(p95 < 3000, $"P95 = {p95} ms, vượt 3.000 ms.");
        Assert.True(sent >= ok && waiting == 0, $"Mới gửi {sent}/{ok} SMS xác nhận, {waiting} tin đang chờ.");
        Assert.True(maxSms < 3, $"SMS chậm nhất {maxSms:F1} giây, vượt 3 giây.");
    }

    private static (int Sent, int Waiting, double AvgSeconds, double MaxSeconds) ReadConfirmationSms(DateTime sinceUtc)
    {
        using var connection = new SqlConnection(Environment.GetEnvironmentVariable("PERF_CONNECTION")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=HospitalBookingDb;Trusted_Connection=True;TrustServerCertificate=True");
        connection.Open();
        using var command = new SqlCommand("""
            SELECT COUNT(SentAt), COUNT(*) - COUNT(SentAt),
                   ISNULL(AVG(DATEDIFF(ms, CreatedAt, SentAt) / 1000.0), 0), ISNULL(MAX(DATEDIFF(ms, CreatedAt, SentAt) / 1000.0), 0)
            FROM OutboxMessages WHERE Type = 'SMS' AND Payload LIKE '%CONFIRMATION%' AND CreatedAt >= @since
            """, connection);
        command.Parameters.AddWithValue("@since", sinceUtc);
        using var reader = command.ExecuteReader();
        reader.Read();
        return (reader.GetInt32(0), reader.GetInt32(1), (double)reader.GetDecimal(2), (double)reader.GetDecimal(3));
    }
}
