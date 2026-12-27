using System.Net.Http.Json;
using HospitalBooking.Web.Infrastructure.Options;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HospitalBooking.Web.Integrations.His;

/// <summary>
/// Adapter gọi HIS thật qua HTTP/JSON. HttpClient "His" được đăng ký kèm Microsoft.Extensions.Http.Resilience
/// (timeout, thử lại, ngắt mạch). Chọn bằng cấu hình His:Provider = "Http".
/// </summary>
public class HisHttpAdapter : IHisGateway
{
    public const string ClientName = "His";

    private readonly IHttpClientFactory _factory;
    private readonly IOptionsMonitor<HisOptions> _options;
    private readonly ILogger<HisHttpAdapter> _logger;

    public HisHttpAdapter(IHttpClientFactory factory, IOptionsMonitor<HisOptions> options, ILogger<HisHttpAdapter> logger)
    {
        _factory = factory;
        _options = options;
        _logger = logger;
    }

    public Task<HisSyncResult> SyncAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
        => PostAsync("appointments", messageId, payload, ct);

    public Task<HisSyncResult> CancelAppointmentAsync(Guid messageId, string payload, CancellationToken ct = default)
        => PostAsync("appointments/cancel", messageId, payload, ct);

    private async Task<HisSyncResult> PostAsync(string path, Guid messageId, string payload, CancellationToken ct)
    {
        try
        {
            var client = _factory.CreateClient(ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Message-Id", messageId.ToString());
            if (!string.IsNullOrWhiteSpace(_options.CurrentValue.ApiKey))
                request.Headers.Add("X-His-Api-Key", _options.CurrentValue.ApiKey);

            using var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return new HisSyncResult(true);

            _logger.LogWarning("HIS trả mã {Status} cho MessageId={MessageId}", (int)response.StatusCode, messageId);
            return new HisSyncResult(false, $"HIS trả mã {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Polly.CircuitBreaker.BrokenCircuitException or Polly.Timeout.TimeoutRejectedException)
        {
            _logger.LogWarning(ex, "Không gọi được HIS cho MessageId={MessageId}", messageId);
            return new HisSyncResult(false, ex.Message);
        }
    }
}
