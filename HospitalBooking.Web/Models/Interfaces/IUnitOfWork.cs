namespace HospitalBooking.Web.Models.Interfaces;

public interface ITransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    /// <summary>Lưu thay đổi; trả về false khi dữ liệu vừa bị giao dịch khác thay đổi (RowVersion, chỉ mục duy nhất, khóa ngoại).</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
    Task<ITransactionScope> BeginTransactionAsync(CancellationToken ct = default);
}
