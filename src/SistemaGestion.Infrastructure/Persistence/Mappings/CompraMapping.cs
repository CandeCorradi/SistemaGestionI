using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Infrastructure.Persistence.Mappings;

/// <summary>
/// Mapeo de compras a proveedor (Fase 3, functional-spec §7A). El número
/// correlativo es único y la FK al proveedor es Restrict para conservar el
/// historial (AGENTS.md §57).
/// </summary>
public sealed class CompraMapping : IEntityTypeConfiguration<Compra>
{
    public void Configure(EntityTypeBuilder<Compra> builder)
    {
        builder.ToTable("Compras");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Numero)
            .IsRequired()
            .HasMaxLength(Compra.MaxNumeroLength);

        builder.Property(c => c.Fecha).IsRequired();

        builder.Property(c => c.Estado)
            .HasDefaultValue(EstadoCompra.Borrador)
            .IsConcurrencyToken();

        builder.Property(c => c.Observaciones)
            .HasMaxLength(Compra.MaxObservacionesLength);

        builder.Property(c => c.Total)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m);

        builder.Property(c => c.FechaCreacion)
            .HasDefaultValueSql("now()");

        builder.Property(c => c.MotivoCancelacion)
            .HasMaxLength(Compra.MaxMotivoCancelacionLength);

        builder.HasOne(c => c.Proveedor)
            .WithMany()
            .HasForeignKey(c => c.ProveedorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Usuario)
            .WithMany()
            .HasForeignKey(c => c.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.Detalles)
            .WithOne(d => d.Compra)
            .HasForeignKey(d => d.CompraId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(c => c.Historial)
            .WithOne(h => h.Compra)
            .HasForeignKey(h => h.CompraId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.Numero).IsUnique();
        builder.HasIndex(c => c.ProveedorId);
        builder.HasIndex(c => new { c.Estado, c.Fecha });
        builder.HasIndex(c => c.Fecha);
    }
}
