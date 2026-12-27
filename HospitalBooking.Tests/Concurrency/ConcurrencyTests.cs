using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.Models.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Concurrency;

/// <summary>C01: 100 yêu cầu giữ cùng một khung giờ, lặp 20 lần (QAS-REL-01).</summary>
public class ConcurrencyTests : DbTestBase
{
    public ConcurrencyTests(DbFixture fixture) : base(fixture) { }

    [Fact]
    public async Task C01_Tran_100_yeu_cau_giu_cung_mot_khung_chi_mot_thanh_cong()
    {
        for (int round = 0; round < 20; round++)
        {
            var f = await WithDbAsync(db => TestData.CreateAsync(db, Clock, TimeSpan.FromHours(48)));

            var tasks = Enumerable.Range(0, 100).Select(async i =>
            {
                await using var scope = Host.Scope();
                var slots = scope.ServiceProvider.GetRequiredService<SlotService>();
                var (ok, _) = await slots.TryHoldAsync(f.SlotId, "user-" + i);
                return ok;
            });

            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, results.Count(r => r));
        }
    }
}
