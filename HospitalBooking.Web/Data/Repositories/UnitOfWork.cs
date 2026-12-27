using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HospitalBooking.Web.Data.Repositories;

internal sealed class EfTransactionScope : ITransactionScope
{
    private readonly IDbContextTransaction _tx;

    public EfTransactionScope(IDbContextTransaction tx) => _tx = tx;

    public Task CommitAsync(CancellationToken ct = default) => _tx.CommitAsync(ct);
    public Task RollbackAsync(CancellationToken ct = default) => _tx.RollbackAsync(ct);
    public ValueTask DisposeAsync() => _tx.DisposeAsync();
}

public class UnitOfWork : IUnitOfWork
{
    private readonly BookingDbContext _db;

    public UnitOfWork(BookingDbContext db) => _db = db;

    public Task<int> SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException) // gồm cả DbUpdateConcurrencyException
        {
            return false;
        }
    }

    public async Task<ITransactionScope> BeginTransactionAsync(CancellationToken ct = default)
        => new EfTransactionScope(await _db.Database.BeginTransactionAsync(ct));
}
