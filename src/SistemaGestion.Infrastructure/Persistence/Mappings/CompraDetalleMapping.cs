using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Infrastructure.Persistence.Mappings;

public sealed class CompraDetalleMapping : IEntityTypeConfiguration<CompraDetalle>
{
    public void Configure(EntityTypeBuilder<CompraDetalle> builder)
    {
        builder.ToTable("CompraDetalles");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.Descripcion)
            .IsRequired()
            .HasMaxLength(CompraDetalle.MaxDescripcionLength);

        builder.Property(d => d.Cantidad).IsRequired();

        builder.Property(d => d.CostoUnitario).HasPrecision(18, 2);

        builder.Property(d => d.Subtotal).HasPrecision(18, 2);

        builder.HasOne(d => d.Producto)
            .WithMany()
            .HasForeignKey(d => d.ProductoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => d.ProductoId);

        // Un producto no puede repetirse dentro de la misma compra: la
        // unificación de cantidades se valida también en el dominio.
        builder.HasIndex(d => new { d.CompraId, d.ProductoId }).IsUnique();
    }
}
