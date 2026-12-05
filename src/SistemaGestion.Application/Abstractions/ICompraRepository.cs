using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.Application.Abstractions;

/// <summary>
/// Persistencia de compras a proveedor (Fase 3). La implementación EF Core +
/// PostgreSQL vive en Infrastructure. La recepción de mercadería se ejecuta
/// allí porque debe ser atómica con el stock (AGENTS.md §55/§56).
/// </summary>
public interface ICompraRepository
{
    Task<PagedResult<Compra>> GetPagedAsync(
        int page,
        int pageSize,
        int? proveedorId,
        EstadoCompra? estado,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? search,
        CancellationToken cancellationToken = default);

    /// <summary>Compra con proveedor, usuario, detalles e historial (solo lectura).</summary>
    Task<Compra?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Compra con detalles e historial rastreada por EF Core para aplicar
    /// transiciones (Confirmar/Cancelar). Devuelve null si no existe.
    /// </summary>
    Task<Compra?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persiste una compra nueva. El número correlativo se obtiene de una
    /// secuencia de PostgreSQL para que sea seguro ante concurrencia.
    /// </summary>
    Task<Compra> AddAsync(Compra compra, CancellationToken cancellationToken = default);

    Task UpdateAsync(Compra compra, CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirma la compra y registra el ingreso de stock de forma atómica.
    /// Si la compra ya está recibida no genera movimientos nuevos
    /// (idempotencia).
    /// </summary>
    Task<RecepcionCompraResultado> RecibirAsync(
        int compraId,
        int usuarioId,
        DateTime fechaUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Compras del proveedor con sus detalles (para cuenta corriente).</summary>
    Task<IReadOnlyList<Compra>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default);

    /// <summary>Suma de compras recibidas del proveedor (deuda generada).</summary>
    Task<decimal> GetTotalRecibidoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default);
}

/// <summary>Resultado de la recepción atómica de una compra.</summary>
public enum RecepcionCompraResultado
{
    Recibida,
    YaRecibida,
    NoEncontrada,
    EstadoInvalido,
    ConflictoStock,
}
