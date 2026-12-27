using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>Lớp cơ sở cho test cần CSDL thật. Thời điểm gốc: 18/12/2026 09:00 giờ Việt Nam.</summary>
public abstract class DbTestBase : IClassFixture<DbFixture>, IAsyncLifetime
{
    protected static readonly DateTime BaseUtc = new(2026, 12, 18, 2, 0, 0, DateTimeKind.Utc);

    protected DbTestBase(DbFixture fixture)
    {
        Db = fixture.Database;
        Clock = new FakeClock(BaseUtc);
    }

    protected TestDatabase Db { get; }
    protected FakeClock Clock { get; }
    protected TestHost Host { get; private set; } = null!;

    /// <summary>Gateway HIS dùng trong test; mặc định là simulator.</summary>
    protected virtual IHisGateway? His => null;

    public Task InitializeAsync()
    {
        Host = new TestHost(Db.ConnectionString, Clock, his: His);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await Host.DisposeAsync();

    protected async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider);
    }

    protected async Task WithDbAsync(Func<BookingDbContext, Task> action)
    {
        await using var scope = Host.Scope();
        await action(scope.ServiceProvider.GetRequiredService<BookingDbContext>());
    }

    protected async Task<T> WithDbAsync<T>(Func<BookingDbContext, Task<T>> action)
    {
        await using var scope = Host.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<BookingDbContext>());
    }
}
