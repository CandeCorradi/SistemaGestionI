using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.API.IntegrationTests.Fakes;

/// <summary>Fake en memoria de pagos a proveedores para tests de API.</summary>
public sealed class FakePagoProveedorRepository : IPagoProveedorRepository
{
    private readonly List<PagoProveedor> _pagos = new();

    private int _nextId = 1;

    public IReadOnlyList<PagoProveedor> All => _pagos;

    public PagoProveedor Seed(
        int proveedorId,
        decimal importe,
        int? compraId = null,
        EstadoPagoProveedor estado = EstadoPagoProveedor.Registrado)
    {
        var pago = PagoProveedor.Crear(
            proveedorId,
            compraId,
            importe,
            new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            MetodoPago.Efectivo,
            referencia: null,
            notas: null,
            usuarioId: 1);
        pago.Id = _nextId++;

        if (estado == EstadoPagoProveedor.Anulado)
        {
            pago.Anular(
                "Anulado en seed",
                new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
                usuarioId: 1);
        }

        _pagos.Add(pago);
        return pago;
    }

    public Task AddAsync(PagoProveedor pago, CancellationToken cancellationToken = default)
    {
        if (pago.ClaveIdempotencia is not null
            && _pagos.Any(p => p.ProveedorId == pago.ProveedorId
                && p.ClaveIdempotencia == pago.ClaveIdempotencia))
        {
            throw new InvalidOperationException(
                "Ya existe un pago registrado con la misma clave de idempotencia.");
        }

        pago.Id = _nextId++;
        _pagos.Add(pago);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(PagoProveedor pago, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<PagoProveedor?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos.FirstOrDefault(p => p.Id == id));

    public Task<PagoProveedor?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<PagoProveedor>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PagoProveedor>>(
            _pagos.Where(p => p.ProveedorId == proveedorId)
                .OrderByDescending(p => p.FechaPago)
                .ThenByDescending(p => p.Id)
                .ToList());

    public Task<decimal> GetTotalPagadoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos
            .Where(p => p.ProveedorId == proveedorId
                && p.Estado == EstadoPagoProveedor.Registrado)
            .Sum(p => p.Importe));

    public Task<decimal> GetTotalPagadoCompraAsync(
        int compraId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos
            .Where(p => p.CompraId == compraId
                && p.Estado == EstadoPagoProveedor.Registrado)
            .Sum(p => p.Importe));

    public Task<bool> ClaveExisteAsync(
        int proveedorId,
        string claveIdempotencia,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos.Any(p => p.ProveedorId == proveedorId
            && p.ClaveIdempotencia == claveIdempotencia));
}
