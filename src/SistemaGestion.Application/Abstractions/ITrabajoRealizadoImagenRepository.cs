using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Application.Abstractions;

/// <summary>
/// Contrato de persistencia de imágenes de trabajos realizados: sólo
/// referencias al storage externo (BR-101).
/// </summary>
public interface ITrabajoRealizadoImagenRepository
{
    Task<IReadOnlyList<TrabajoRealizadoImagen>> GetByTrabajoAsync(
        int trabajoRealizadoId,
        CancellationToken cancellationToken = default);

    /// <summary>Carga por lote para listados (evita N+1, AGENTS.md §62).</summary>
    Task<IReadOnlyList<TrabajoRealizadoImagen>> GetByTrabajoIdsAsync(
        IReadOnlyCollection<int> trabajoIds,
        CancellationToken cancellationToken = default);

    Task<TrabajoRealizadoImagen?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Siguiente posición libre de la galería (máximo actual + 1), para no
    /// repetir un <c>Orden</c> existente.
    /// </summary>
    Task<int> GetNextOrderAsync(int trabajoRealizadoId, CancellationToken cancellationToken = default);

    Task<TrabajoRealizadoImagen> AddAsync(
        TrabajoRealizadoImagen imagen,
        CancellationToken cancellationToken = default);

    /// <summary>Persiste un cambio de referencia (reemplazo de imagen).</summary>
    Task UpdateAsync(
        TrabajoRealizadoImagen imagen,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persiste el nuevo orden de la galería en una sola operación, para
    /// que la normalización 0..n-1 no quede a medias.
    /// </summary>
    Task UpdateRangeAsync(
        IReadOnlyList<TrabajoRealizadoImagen> imagenes,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(TrabajoRealizadoImagen imagen, CancellationToken cancellationToken = default);

    Task DeleteByTrabajoAsync(int trabajoRealizadoId, CancellationToken cancellationToken = default);
}
