using BrightPath.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace BrightPath.Infrastructure.Persistence;

internal sealed class EfUnitOfWork(BrightPathDbContext dbContext) : IUnitOfWork
{
    public async Task<ITransaction> BeginTransactionAsync(CancellationToken ct)
    {
        var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        return new EfTransaction(transaction);
    }

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ExclusionViolation,
        } pg)
        {
            throw new SlotTakenException(GetSlotKind(pg.ConstraintName), ex);
        }
    }

    /// <summary>The exclusion constraints from the <c>ExclusionConstraints</c> migration.</summary>
    private static SlotKind GetSlotKind(string? constraint) => constraint switch
    {
        "ex_sessions_room_slot" => SlotKind.Room,
        "ex_sessions_tutor_slot" => SlotKind.Tutor,
        _ => SlotKind.Student,
    };

    private sealed class EfTransaction(IDbContextTransaction transaction) : ITransaction
    {
        public Task CommitAsync(CancellationToken ct) => transaction.CommitAsync(ct);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
