using System.Reflection;
using HospitalBooking.Web.Models.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;
using Xunit;

namespace HospitalBooking.Tests.Architecture;

/// <summary>Kiểm tra quy tắc phụ thuộc bằng NetArchTest (BKT3, tiêu chí 4).</summary>
public class ArchitectureTests
{
    private static readonly System.Reflection.Assembly Web = typeof(RefundPolicy).Assembly;

    [Fact]
    public void Controllers_va_Views_khong_phu_thuoc_Data_hoac_Integrations()
    {
        var r = Types.InAssembly(Web)
            .That().ResideInNamespace("HospitalBooking.Web.Controllers").Or().ResideInNamespace("HospitalBooking.Web.Areas.Admin.Controllers")
            .Or().ResideInNamespace("AspNetCoreGeneratedDocument") // các View Razor sau khi biên dịch
            .ShouldNot().HaveDependencyOnAny("HospitalBooking.Web.Data", "HospitalBooking.Web.Integrations")
            .GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void Models_Services_khong_phu_thuoc_Data_Integrations_hoac_BackgroundJobs()
    {
        var r = Types.InAssembly(Web)
            .That().ResideInNamespace("HospitalBooking.Web.Models.Services")
            .ShouldNot().HaveDependencyOnAny("HospitalBooking.Web.Data", "HospitalBooking.Web.Integrations", "HospitalBooking.Web.BackgroundJobs")
            .GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void Models_Services_khong_phu_thuoc_Microsoft_AspNetCore_Mvc()
    {
        var r = Types.InAssembly(Web)
            .That().ResideInNamespace("HospitalBooking.Web.Models.Services")
            .ShouldNot().HaveDependencyOn("Microsoft.AspNetCore.Mvc")
            .GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? Array.Empty<string>()));
    }

    private static IEnumerable<MethodInfo> Actions => Web.GetTypes()
        .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        .Where(m => !m.IsSpecialName);

    private static bool Has<T>(MethodInfo action) where T : Attribute
        => action.IsDefined(typeof(T), true) || action.DeclaringType!.IsDefined(typeof(T), true);

    /// <summary>Mỗi đường dẫn phải nói rõ ai được vào: yêu cầu đăng nhập (Authorize) hoặc công khai (AllowAnonymous).</summary>
    [Fact]
    public void Moi_duong_dan_deu_khai_bao_quyen_truy_cap()
        => Assert.Empty(Actions.Where(m => !Has<AuthorizeAttribute>(m) && !Has<AllowAnonymousAttribute>(m)).Select(Name));

    /// <summary>Mọi POST đều kiểm tra token chống giả mạo, trừ hai đường dẫn cho hệ thống ngoài gọi (xác thực bằng chữ ký và khóa API).</summary>
    [Fact]
    public void Moi_POST_deu_kiem_tra_token_chong_gia_mao()
        => Assert.Equal(["HisWebhookController.DoctorScheduleChange", "PaymentController.Callback"],
            Actions.Where(m => m.IsDefined(typeof(HttpPostAttribute), true) && !Has<ValidateAntiForgeryTokenAttribute>(m)).Select(Name).Order());

    private static string Name(MethodInfo m) => $"{m.DeclaringType!.Name}.{m.Name}";
}
