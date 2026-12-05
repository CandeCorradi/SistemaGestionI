using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.API.IntegrationTests.Fakes;

/// <summary>
/// Fake en memoria de compras para tests de API. Simula la recepción
/// idempotente y el ingreso de stock compartiendo el repositorio de
/// productos del test.
/// </summary>
public sealed class FakeCompraRepository : ICompraRepository
{
    private readonly FakeProductoRepository _productos;

    private readonly List<Compra> _compras = new();

    private readonly List<MovimientoStock> _movimientos = new();

    private int _nextId = 1;

    public FakeCompraRepository(FakeProductoRepository productos)
    {
        _productos = productos;
    }

    public IReadOnlyList<Compra> All => _compras;

    public IReadOnlyList<MovimientoStock> Movimientos => _movimientos;

    public bool FailNextReceipt { get; set; }

    public Compra Seed(
        int proveedorId,
        EstadoCompra estado = EstadoCompra.Borrador,
        decimal total = 100m,
        IReadOnlyList<CompraDetalleDatos>? detalles = null,
        string? numero = null)
    {
        var fecha = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
        var compra = Compra.Crear(
            proveedorId,
            usuarioId: 1,
            fecha,
            fecha,
            observaciones: null,
            detalles ?? new[] { new CompraDetalleDatos(1, "Detalle", 1, total) });
        compra.AsignarNumero(numero ?? $"C-{_nextId:D6}");

        if (estado is EstadoCompra.Confirmada or EstadoCompra.Recibida)
        {
            compra.Confirmar(fecha);
        }

        if (estado == EstadoCompra.Recibida)
        {
            compra.Recibir(fecha);
        }

        if (estado == EstadoCompra.Cancelada)
        {
            compra.Cancelar("Seed", fecha);
        }

        compra.Id = _nextId++;
        _compras.Add(compra);
        return compra;
    }

    public Task<PagedResult<Compra>> GetPagedAsync(
        int page,
        int pageSize,
        int? proveedorId,
        EstadoCompra? estado,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? search,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<Compra> query = _compras;

        if (proveedorId.HasValue)
        {
            query = query.Where(c => c.ProveedorId == proveedorId.Value);
        }

        if (estado.HasValue)
        {
            query = query.Where(c => c.Estado == estado.Value);
        }

        var list = query.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id).ToList();

        return Task.FromResult(new PagedResult<Compra>
        {
            Items = list.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalItems = list.Count,
        });
    }

    public Task<Compra?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(_compras.FirstOrDefault(c => c.Id == id));

    public Task<Compra?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_compras.FirstOrDefault(c => c.Id == id));

    public Task<Compra> AddAsync(Compra compra, CancellationToken cancellationToken = default)
    {
        compra.Id = _nextId++;
        if (string.IsNullOrWhiteSpace(compra.Numero))
        {
            compra.AsignarNumero($"C-{compra.Id:D6}");
        }

        compra.Historial.Add(CompraHistorial.Crear(
            compra.Id,
            null,
            EstadoCompra.Borrador,
            compra.FechaCreacion,
            compra.UsuarioId,
            "Compra creada."));
        _compras.Add(compra);
        return Task.FromResult(compra);
    }

    public Task UpdateAsync(Compra compra, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<RecepcionCompraResultado> RecibirAsync(
        int compraId,
        int usuarioId,
        DateTime fechaUtc,
        CancellationToken cancellationToken = default)
    {
        var compra = _compras.FirstOrDefault(c => c.Id == compraId);
        if (compra is null)
        {
            return Task.FromResult(RecepcionCompraResultado.NoEncontrada);
        }

        if (compra.Estado == EstadoCompra.Recibida)
        {
            return Task.FromResult(RecepcionCompraResultado.YaRecibida);
        }

        if (compra.Estado != EstadoCompra.Confirmada)
        {
            return Task.FromResult(RecepcionCompraResultado.EstadoInvalido);
        }

        if (FailNextReceipt)
        {
            FailNextReceipt = false;
            return Task.FromResult(RecepcionCompraResultado.ConflictoStock);
        }

        foreach (var detalle in compra.Detalles)
        {
            var producto = _productos.FindById(detalle.ProductoId);
            if (producto is null || !producto.Activo)
            {
                return Task.FromResult(RecepcionCompraResultado.ConflictoStock);
            }
        }

        foreach (var detalle in compra.Detalles)
        {
            var producto = _productos.FindById(detalle.ProductoId)!;
            var movimiento = MovimientoStock.Crear(
                detalle.ProductoId,
                TipoMovimientoStock.Ingreso,
                detalle.Cantidad,
                producto.StockActual,
                usuarioId,
                fechaUtc,
                motivo: $"Recepción de compra {compra.Numero}",
                referencia: compra.Numero,
                compraId: compra.Id);
            producto.FijarStock(movimiento.StockPosterior);
            movimiento.Id = _movimientos.Count == 0 ? 1 : _movimientos.Max(m => m.Id) + 1;
            _movimientos.Add(movimiento);
        }

        compra.Recibir(fechaUtc);
        compra.Historial.Add(CompraHistorial.Crear(
            compra.Id,
            EstadoCompra.Confirmada,
            EstadoCompra.Recibida,
            fechaUtc,
            usuarioId,
            "Mercadería recibida; stock ingresado."));

        return Task.FromResult(RecepcionCompraResultado.Recibida);
    }

    public Task<IReadOnlyList<Compra>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Compra>>(
            _compras.Where(c => c.ProveedorId == proveedorId)
                .OrderByDescending(c => c.Fecha)
                .ThenByDescending(c => c.Id)
                .ToList());

    public Task<decimal> GetTotalRecibidoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_compras
            .Where(c => c.ProveedorId == proveedorId && c.Estado == EstadoCompra.Recibida)
            .Sum(c => c.Total));
}
