using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Application.Abstractions;

/// <summary>
/// Contrato de persistencia de imágenes de producto: sólo referencias al
/// storage externo (BR-101).
/// </summary>
public interface IProductoImagenRepository
{
    Task<IReadOnlyList<ProductoImagen>> GetByProductoAsync(
        int productoId,
        CancellationToken cancellationToken = default);

    /// <summary>Carga por lote para listados (evita N+1, AGENTS.md §62).</summary>
    Task<IReadOnlyList<ProductoImagen>> GetByProductoIdsAsync(
        IReadOnlyCollection<int> productoIds,
        CancellationToken cancellationToken = default);

    Task<ProductoImagen?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Siguiente posición libre de la galería (máximo actual + 1), para no
    /// repetir un <c>Orden</c> existente.
    /// </summary>
    Task<int> GetNextOrderAsync(int productoId, CancellationToken cancellationToken = default);

    Task<ProductoImagen> AddAsync(ProductoImagen imagen, CancellationToken cancellationToken = default);

    /// <summary>Persiste un cambio de referencia (reemplazo de imagen).</summary>
    Task UpdateAsync(ProductoImagen imagen, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persiste el nuevo orden de la galería en una sola operación, para
    /// que la normalización 0..n-1 no quede a medias.
    /// </summary>
    Task UpdateRangeAsync(
        IReadOnlyList<ProductoImagen> imagenes,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(ProductoImagen imagen, CancellationToken cancellationToken = default);
}
