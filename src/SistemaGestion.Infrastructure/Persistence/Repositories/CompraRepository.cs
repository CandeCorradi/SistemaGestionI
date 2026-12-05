using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persistencia de compras con EF Core + PostgreSQL.
///
/// - El número correlativo se obtiene de la secuencia <c>CompraNumeroSeq</c>
///   (segura ante concurrencia).
/// - La recepción bloquea la fila de la compra, valida el estado y aplica
///   los ingresos de stock con CAS dentro de una única transacción. Un
///   reintento sobre una compra ya recibida no duplica movimientos.
/// </summary>
public sealed class CompraRepository : ICompraRepository
{
    private const string SecuenciaNumero = "CompraNumeroSeq";

    private readonly SistemaGestionDbContext _context;

    public CompraRepository(SistemaGestionDbContext context)
    {
        _context = context;
    }

    public async Task<PagedResult<Compra>> GetPagedAsync(
        int page,
        int pageSize,
        int? proveedorId,
        EstadoCompra? estado,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Compras
            .AsNoTracking()
            .Include(c => c.Proveedor)
            .AsQueryable();

        if (proveedorId.HasValue)
        {
            query = query.Where(c => c.ProveedorId == proveedorId.Value);
        }

        if (estado.HasValue)
        {
            query = query.Where(c => c.Estado == estado.Value);
        }

        if (dateFrom.HasValue)
        {
            var desde = DateTime.SpecifyKind(dateFrom.Value.Date, DateTimeKind.Utc);
            query = query.Where(c => c.Fecha >= desde);
        }

        if (dateTo.HasValue)
        {
            var hasta = DateTime.SpecifyKind(dateTo.Value.Date, DateTimeKind.Utc).AddDays(1);
            query = query.Where(c => c.Fecha < hasta);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.ToLower();
            query = query.Where(c =>
                c.Numero.ToLower().Contains(term)
                || (c.Proveedor != null && c.Proveedor.Nombre.ToLower().Contains(term))
                || (c.Observaciones != null && c.Observaciones.ToLower().Contains(term)));
        }

        var totalItems = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(c => c.Fecha)
            .ThenByDescending(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Compra>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
        };
    }

    public Task<Compra?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => _context.Compras
            .AsNoTracking()
            .Include(c => c.Proveedor)
            .Include(c => c.Usuario)
            .Include(c => c.Detalles)
                .ThenInclude(d => d.Producto)
            .Include(c => c.Historial)
                .ThenInclude(h => h.Usuario)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Compra?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
        => _context.Compras
            .Include(c => c.Detalles)
            .Include(c => c.Historial)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<Compra> AddAsync(
        Compra compra,
        CancellationToken cancellationToken = default)
    {
        var numero = await _context.Database
            .SqlQueryRaw<long>($"SELECT nextval('\"{SecuenciaNumero}\"') AS \"Value\"")
            .SingleAsync(cancellationToken);

        compra.AsignarNumero($"C-{numero:D6}");

        _context.Compras.Add(compra);
        await _context.SaveChangesAsync(cancellationToken);

        compra.Historial.Add(CompraHistorial.Crear(
            compra.Id,
            estadoAnterior: null,
            EstadoCompra.Borrador,
            compra.FechaCreacion,
            compra.UsuarioId,
            "Compra creada."));
        await _context.SaveChangesAsync(cancellationToken);

        return compra;
    }

    public async Task UpdateAsync(
        Compra compra,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (_context.Entry(compra).State == EntityState.Detached)
            {
                // Attach (no Update) evita marcar como modificadas las
                // entidades relacionadas ya persistidas.
                _context.Compras.Attach(compra);
                _context.Entry(compra).State = EntityState.Modified;
            }

            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new InvalidOperationException(
                "La compra fue modificada por otro usuario. Volvé a consultarla antes de reintentar.",
                ex);
        }
    }

    public async Task<RecepcionCompraResultado> RecibirAsync(
        int compraId,
        int usuarioId,
        DateTime fechaUtc,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        try
        {
            // Bloquea la fila de la compra: dos recepciones concurrentes se
            // serializan y la segunda observa el estado Recibida.
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"Compras\" WHERE \"Id\" = {compraId} FOR UPDATE",
                cancellationToken);

            var compra = await _context.Compras
                .Include(c => c.Detalles)
                .FirstOrDefaultAsync(c => c.Id == compraId, cancellationToken);

            if (compra is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return RecepcionCompraResultado.NoEncontrada;
            }

            if (compra.Estado == EstadoCompra.Recibida)
            {
                await transaction.RollbackAsync(cancellationToken);
                return RecepcionCompraResultado.YaRecibida;
            }

            if (compra.Estado != EstadoCompra.Confirmada || compra.Detalles.Count == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return RecepcionCompraResultado.EstadoInvalido;
            }

            foreach (var detalle in compra.Detalles)
            {
                var producto = await _context.Productos
                    .FirstOrDefaultAsync(p => p.Id == detalle.ProductoId, cancellationToken);

                if (producto is null || !producto.Activo)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return RecepcionCompraResultado.ConflictoStock;
                }

                MovimientoStock movimiento;
                try
                {
                    movimiento = MovimientoStock.Crear(
                        detalle.ProductoId,
                        TipoMovimientoStock.Ingreso,
                        detalle.Cantidad,
                        producto.StockActual,
                        usuarioId,
                        fechaUtc,
                        motivo: $"Recepción de compra {compra.Numero}",
                        referencia: compra.Numero,
                        compraId: compra.Id);
                }
                catch (ArgumentException)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return RecepcionCompraResultado.ConflictoStock;
                }

                // CAS: sólo aplica si el stock sigue siendo el leído.
                var afectadas = await _context.Productos
                    .Where(p => p.Id == detalle.ProductoId
                        && p.StockActual == movimiento.StockAnterior
                        && p.Activo)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            p => p.StockActual, movimiento.StockPosterior),
                        cancellationToken);

                if (afectadas == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return RecepcionCompraResultado.ConflictoStock;
                }

                _context.MovimientosStock.Add(movimiento);
            }

            compra.Recibir(fechaUtc);
            _context.CompraHistoriales.Add(CompraHistorial.Crear(
                compra.Id,
                EstadoCompra.Confirmada,
                EstadoCompra.Recibida,
                fechaUtc,
                usuarioId,
                "Mercadería recibida; stock ingresado."));

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return RecepcionCompraResultado.Recibida;
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            _context.ChangeTracker.Clear();
            return RecepcionCompraResultado.EstadoInvalido;
        }
        catch (DbUpdateException ex) when (EsDuplicado(ex))
        {
            // El índice único (CompraId, ProductoId) impide duplicar líneas
            // si otro proceso recibió la compra al mismo tiempo.
            await transaction.RollbackAsync(cancellationToken);
            _context.ChangeTracker.Clear();
            return RecepcionCompraResultado.YaRecibida;
        }
    }

    public async Task<IReadOnlyList<Compra>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => await _context.Compras
            .AsNoTracking()
            .Include(c => c.Proveedor)
            .Include(c => c.Detalles)
            .Where(c => c.ProveedorId == proveedorId)
            .OrderByDescending(c => c.Fecha)
            .ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

    public async Task<decimal> GetTotalRecibidoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => await _context.Compras
            .AsNoTracking()
            .Where(c => c.ProveedorId == proveedorId && c.Estado == EstadoCompra.Recibida)
            .SumAsync(c => (decimal?)c.Total, cancellationToken) ?? 0m;

    private static bool EsDuplicado(DbUpdateException ex)
        => ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
}
