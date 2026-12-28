namespace HospitalBooking.Web.Integrations.Notification;

/// <summary>Tiêm lỗi vào cổng SMS giả lập (trang Giả lập hoặc Sms:SimulatorFailureMode) để thử luồng gửi lại của outbox.</summary>
internal static class SmsFailureSimulator
{
    public static async Task ThrowIfFailingAsync(string? mode, CancellationToken ct)
    {
        if (string.Equals(mode, "Timeout", StringComparison.OrdinalIgnoreCase))
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            throw new TimeoutException("SMS Simulator timeout (SimulatorFailureMode=Timeout).");
        }

        if (string.Equals(mode, "Error", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SMS Simulator error (SimulatorFailureMode=Error).");
    }
}
