using HospitalBooking.Web.Models.Services;
using NetArchTest.Rules;
using Xunit;

namespace HospitalBooking.Tests.Architecture;

/// <summary>Kiểm tra quy tắc phụ thuộc bằng NetArchTest (BKT3, tiêu chí 4).</summary>
public class ArchitectureTests
{
    private static readonly System.Reflection.Assembly Web = typeof(RefundPolicy).Assembly;

    [Fact]
    public void Controllers_khong_phu_thuoc_Data_hoac_Integrations()
    {
        var r = Types.InAssembly(Web)
            .That().ResideInNamespace("HospitalBooking.Web.Controllers")
            .ShouldNot().HaveDependencyOnAny("HospitalBooking.Web.Data", "HospitalBooking.Web.Integrations")
            .GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void Models_Services_khong_phu_thuoc_Data_hoac_Integrations()
    {
        var r = Types.InAssembly(Web)
            .That().ResideInNamespace("HospitalBooking.Web.Models.Services")
            .ShouldNot().HaveDependencyOnAny("HospitalBooking.Web.Data", "HospitalBooking.Web.Integrations")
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
}
