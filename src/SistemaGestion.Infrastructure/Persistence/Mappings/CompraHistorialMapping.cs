using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Infrastructure.Persistence.Mappings;

/// <summary>
/// Historial inmutable de las transiciones de una compra (AGENTS.md §18).
/// Las FK son Restrict para no perder trazabilidad.
/// </summary>
public sealed class CompraHistorialMapping : IEntityTypeConfiguration<CompraHistorial>
{
    public void Configure(EntityTypeBuilder<CompraHistorial> builder)
    {
        builder.ToTable("CompraHistoriales");

        builder.HasKey(h => h.Id);

        builder.Property(h => h.FechaUtc).HasDefaultValueSql("now()");

        builder.Property(h => h.Comentario).HasMaxLength(500);

        builder.HasOne(h => h.Usuario)
            .WithMany()
            .HasForeignKey(h => h.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(h => new { h.CompraId, h.FechaUtc });
        builder.HasIndex(h => h.UsuarioId);
    }
}
