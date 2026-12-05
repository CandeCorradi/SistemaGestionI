using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Application.Abstractions;

/// <summary>
/// Persistencia de pagos a proveedores (Fase 3). Separado de
/// <see cref="IPagoRepository"/>: los pagos de clientes y los pagos a
/// proveedores no comparten tabla ni reglas.
/// </summary>
public interface IPagoProveedorRepository
{
    Task AddAsync(PagoProveedor pago, CancellationToken cancellationToken = default);

    Task UpdateAsync(PagoProveedor pago, CancellationToken cancellationToken = default);

    Task<PagoProveedor?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Pago rastreado por EF Core para aplicar la anulación.</summary>
    Task<PagoProveedor?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Pagos del proveedor (registrados y anulados) con compra, usuario y
    /// usuario de anulación, del más reciente al más antiguo.
    /// </summary>
    Task<IReadOnlyList<PagoProveedor>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default);

    /// <summary>Suma de pagos válidos del proveedor (excluye anulados).</summary>
    Task<decimal> GetTotalPagadoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default);

    /// <summary>Suma de pagos válidos imputados a una compra.</summary>
    Task<decimal> GetTotalPagadoCompraAsync(
        int compraId,
        CancellationToken cancellationToken = default);

    /// <summary>Clave de idempotencia ya usada por el proveedor.</summary>
    Task<bool> ClaveExisteAsync(
        int proveedorId,
        string claveIdempotencia,
        CancellationToken cancellationToken = default);
}
