using Microsoft.EntityFrameworkCore;
using SistemaGestion.Application.Abstractions;

namespace SistemaGestion.Infrastructure.Persistence;

/// <summary>
/// Unidad de trabajo basada en la transacción de EF Core/PostgreSQL.
/// Permite coordinar pedidos, historial e inventario en un solo commit
/// (AGENTS.md §55/§56).
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly SistemaGestionDbContext _context;

    public UnitOfWork(SistemaGestionDbContext context)
    {
        _context = context;
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var result = await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
