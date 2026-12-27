using HospitalBooking.Web.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>
/// Cơ sở dữ liệu SQL Server LocalDB riêng cho một lớp kiểm thử. Tạo bằng migration thật,
/// xóa khi kết thúc. Không dùng EF InMemory vì không có khóa và chỉ mục có điều kiện của SQL Server.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public string Name { get; } = "HospitalBookingDb_Test_" + Guid.NewGuid().ToString("N");

    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={Name};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

    public DbContextOptions<BookingDbContext> Options =>
        new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer(ConnectionString).Options;

    public async Task InitializeAsync()
    {
        await using var db = new BookingDbContext(Options);
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
        await using var db = new BookingDbContext(Options);
        await db.Database.EnsureDeletedAsync();
    }
}
