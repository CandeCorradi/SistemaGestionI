using Microsoft.EntityFrameworkCore;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persistencia de imágenes de producto con EF Core + PostgreSQL.
/// Sólo referencias al storage externo (BR-101); lecturas con
/// AsNoTracking (AGENTS.md §26).
/// </summary>
public sealed class ProductoImagenRepository : IProductoImagenRepository
{
    private readonly SistemaGestionDbContext _context;

    public ProductoImagenRepository(SistemaGestionDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<ProductoImagen>> GetByProductoAsync(
        int productoId,
        CancellationToken cancellationToken = default)
        => await _context.ProductoImagenes
            .AsNoTracking()
            .Where(i => i.ProductoId == productoId)
            .OrderBy(i => i.Orden)
            // Desempate estable: datos históricos pueden repetir Orden.
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProductoImagen>> GetByProductoIdsAsync(
        IReadOnlyCollection<int> productoIds,
        CancellationToken cancellationToken = default)
    {
        if (productoIds.Count == 0)
        {
            return [];
        }

        return await _context.ProductoImagenes
            .AsNoTracking()
            .Where(i => productoIds.Contains(i.ProductoId))
            .OrderBy(i => i.ProductoId)
            .ThenBy(i => i.Orden)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<ProductoImagen?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => _context.ProductoImagenes
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<int> GetNextOrderAsync(int productoId, CancellationToken cancellationToken = default)
    {
        // Máximo + 1 en vez de cantidad: con huecos o duplicados históricos,
        // contar imágenes volvería a generar un Orden repetido.
        var max = await _context.ProductoImagenes
            .Where(i => i.ProductoId == productoId)
            .MaxAsync(i => (int?)i.Orden, cancellationToken);

        return (max ?? -1) + 1;
    }

    public async Task<ProductoImagen> AddAsync(ProductoImagen imagen, CancellationToken cancellationToken = default)
    {
        await _context.ProductoImagenes.AddAsync(imagen, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return imagen;
    }

    public async Task UpdateAsync(ProductoImagen imagen, CancellationToken cancellationToken = default)
    {
        // La entidad viene de una consulta sin tracking: adjuntarla y
        // marcar la fila completa como modificada.
        _context.ProductoImagenes.Attach(imagen);
        _context.Entry(imagen).State = EntityState.Modified;
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateRangeAsync(
        IReadOnlyList<ProductoImagen> imagenes,
        CancellationToken cancellationToken = default)
    {
        if (imagenes.Count == 0)
        {
            return;
        }

        // Sólo cambia Orden: no se reescriben rutas ni fechas.
        foreach (var imagen in imagenes)
        {
            _context.ProductoImagenes.Attach(imagen);
            _context.Entry(imagen).Property(i => i.Orden).IsModified = true;
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(ProductoImagen imagen, CancellationToken cancellationToken = default)
    {
        // La entidad viene de una consulta sin tracking: adjuntarla antes.
        _context.ProductoImagenes.Attach(imagen);
        _context.ProductoImagenes.Remove(imagen);
        await _context.SaveChangesAsync(cancellationToken);
    }
}
