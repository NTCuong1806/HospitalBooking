using Xunit;

namespace HospitalBooking.Tests.Infrastructure;

/// <summary>Một CSDL riêng cho mỗi lớp kiểm thử; các test trong lớp tự tạo dữ liệu bằng mã ngẫu nhiên.</summary>
public sealed class DbFixture : IAsyncLifetime
{
    public TestDatabase Database { get; } = new();

    public Task InitializeAsync() => Database.InitializeAsync();

    public Task DisposeAsync() => Database.DisposeAsync();
}
