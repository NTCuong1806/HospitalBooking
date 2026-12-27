namespace HospitalBooking.Web.Infrastructure;
public class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled error. TraceId: {TraceId}", context.TraceIdentifier);
            if (context.Response.HasStarted) throw;
            context.Response.Clear(); context.Response.StatusCode = 500; context.Response.ContentType = "text/html; charset=utf-8";
            var id = System.Net.WebUtility.HtmlEncode(context.TraceIdentifier);
            await context.Response.WriteAsync($"<!doctype html><html lang='vi'><meta charset='utf-8'><title>Lỗi hệ thống</title><h1>Không thể xử lý yêu cầu</h1><p>Vui lòng thử lại. Mã tra cứu: {id}</p><a href='/'>Về trang chủ</a></html>");
        }
    }
}