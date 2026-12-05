using Microsoft.EntityFrameworkCore;
using Npgsql;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persistencia de pagos a proveedores. Los pagos anulados se conservan
/// (baja lógica) y no se computan en los totales.
/// </summary>
public sealed class PagoProveedorRepository : IPagoProveedorRepository
{
    private readonly SistemaGestionDbContext _context;

    public PagoProveedorRepository(SistemaGestionDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        PagoProveedor pago,
        CancellationToken cancellationToken = default)
    {
        _context.PagosProveedor.Add(pago);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (EsClaveDuplicada(ex))
        {
            throw new InvalidOperationException(
                "Ya existe un pago registrado con la misma clave de idempotencia.", ex);
        }
    }

    public async Task UpdateAsync(
        PagoProveedor pago,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (_context.Entry(pago).State == EntityState.Detached)
            {
                // Attach (no Update) evita reescribir proveedor, compra o
                // usuarios incluidos en la lectura de solo lectura.
                _context.PagosProveedor.Attach(pago);
                _context.Entry(pago).State = EntityState.Modified;
            }

            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new InvalidOperationException(
                "El pago fue modificado por otro usuario. Volvé a consultarlo antes de reintentar.",
                ex);
        }
    }

    public Task<PagoProveedor?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
        => _context.PagosProveedor
            .AsNoTracking()
            .Include(p => p.Proveedor)
            .Include(p => p.Compra)
            .Include(p => p.Usuario)
            .Include(p => p.UsuarioAnulacion)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<PagoProveedor?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
        => _context.PagosProveedor
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PagoProveedor>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => await _context.PagosProveedor
            .AsNoTracking()
            .Include(p => p.Proveedor)
            .Include(p => p.Compra)
            .Include(p => p.Usuario)
            .Include(p => p.UsuarioAnulacion)
            .Where(p => p.ProveedorId == proveedorId)
            .OrderByDescending(p => p.FechaPago)
            .ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);

    public async Task<decimal> GetTotalPagadoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => await _context.PagosProveedor
            .AsNoTracking()
            .Where(p => p.ProveedorId == proveedorId
                && p.Estado == EstadoPagoProveedor.Registrado)
            .SumAsync(p => (decimal?)p.Importe, cancellationToken) ?? 0m;

    public async Task<decimal> GetTotalPagadoCompraAsync(
        int compraId,
        CancellationToken cancellationToken = default)
        => await _context.PagosProveedor
            .AsNoTracking()
            .Where(p => p.CompraId == compraId
                && p.Estado == EstadoPagoProveedor.Registrado)
            .SumAsync(p => (decimal?)p.Importe, cancellationToken) ?? 0m;

    public Task<bool> ClaveExisteAsync(
        int proveedorId,
        string claveIdempotencia,
        CancellationToken cancellationToken = default)
        => _context.PagosProveedor
            .AsNoTracking()
            .AnyAsync(
                p => p.ProveedorId == proveedorId
                    && p.ClaveIdempotencia == claveIdempotencia,
                cancellationToken);

    private static bool EsClaveDuplicada(DbUpdateException ex)
        => ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
}
