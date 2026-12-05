using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Application.UnitTests;

/// <summary>
/// Repositorio de imágenes en memoria para tests de unidad.
/// </summary>
public sealed class FakeProductoImagenRepository : IProductoImagenRepository
{
    private readonly List<ProductoImagen> _imagenes = [];

    public IReadOnlyList<ProductoImagen> All => _imagenes;

    /// <summary>Simula un fallo de persistencia al agregar (limpieza de huérfanos).</summary>
    public bool ThrowOnAdd { get; set; }

    /// <summary>Simula un fallo de persistencia al reemplazar (limpieza de huérfanos).</summary>
    public bool ThrowOnUpdate { get; set; }

    public ProductoImagen Seed(int productoId, string? path = null, int orden = 0)
    {
        var imagen = ProductoImagen.Crear(
            productoId,
            path ?? $"productos/{productoId}/img-{_imagenes.Count + 1}.jpg",
            orden);
        imagen.Id = _imagenes.Count == 0 ? 1 : _imagenes.Max(i => i.Id) + 1;
        _imagenes.Add(imagen);
        return imagen;
    }

    public Task<IReadOnlyList<ProductoImagen>> GetByProductoAsync(
        int productoId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ProductoImagen>>(
            _imagenes
                .Where(i => i.ProductoId == productoId)
                .OrderBy(i => i.Orden)
                .ThenBy(i => i.Id)
                .ToList());

    public Task<IReadOnlyList<ProductoImagen>> GetByProductoIdsAsync(
        IReadOnlyCollection<int> productoIds,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ProductoImagen>>(
            _imagenes
                .Where(i => productoIds.Contains(i.ProductoId))
                .OrderBy(i => i.ProductoId)
                .ThenBy(i => i.Orden)
                .ToList());

    public Task<ProductoImagen?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(_imagenes.FirstOrDefault(i => i.Id == id));

    public Task<int> GetNextOrderAsync(int productoId, CancellationToken cancellationToken = default)
        => Task.FromResult(
            _imagenes.Where(i => i.ProductoId == productoId)
                .Select(i => i.Orden)
                .DefaultIfEmpty(-1)
                .Max() + 1);

    public Task<ProductoImagen> AddAsync(ProductoImagen imagen, CancellationToken cancellationToken = default)
    {
        if (ThrowOnAdd)
        {
            throw new InvalidOperationException("Fallo simulado de persistencia de imagen.");
        }

        imagen.Id = _imagenes.Count == 0 ? 1 : _imagenes.Max(i => i.Id) + 1;
        _imagenes.Add(imagen);
        return Task.FromResult(imagen);
    }

    public Task UpdateAsync(ProductoImagen imagen, CancellationToken cancellationToken = default)
    {
        if (ThrowOnUpdate)
        {
            throw new InvalidOperationException("Fallo simulado de persistencia de imagen.");
        }

        return Task.CompletedTask;
    }

    public Task UpdateRangeAsync(
        IReadOnlyList<ProductoImagen> imagenes,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task DeleteAsync(ProductoImagen imagen, CancellationToken cancellationToken = default)
    {
        _imagenes.RemoveAll(i => i.Id == imagen.Id);
        return Task.CompletedTask;
    }
}
