using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaGestion.Domain.Entities;

namespace SistemaGestion.Infrastructure.Persistence.Mappings;

/// <summary>
/// Mapeo de movimientos de inventario (tabla MovimientosStock). FK con
/// DeleteBehavior.Restrict para preservar el historial (AGENTS.md §57:
/// nunca eliminar físicamente información histórica crítica).
/// </summary>
public sealed class MovimientoStockMapping : IEntityTypeConfiguration<MovimientoStock>
{
    public void Configure(EntityTypeBuilder<MovimientoStock> builder)
    {
        builder.ToTable("MovimientosStock");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.ProductoId).IsRequired();
        builder.Property(m => m.Cantidad).IsRequired();
        builder.Property(m => m.StockAnterior).IsRequired();
        builder.Property(m => m.StockPosterior).IsRequired();
        builder.Property(m => m.Motivo).HasMaxLength(500);
        builder.Property(m => m.Referencia).HasMaxLength(100);
        builder.Property(m => m.Fecha).IsRequired();

        builder.HasOne(m => m.Producto)
            .WithMany()
            .HasForeignKey(m => m.ProductoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(m => m.Usuario)
            .WithMany()
            .HasForeignKey(m => m.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        // Recepción de compras: el movimiento queda vinculado a la compra.
        // El índice único impide duplicar el ingreso de una misma línea si
        // la recepción se reintenta (idempotencia a nivel de base).
        builder.HasOne(m => m.Compra)
            .WithMany()
            .HasForeignKey(m => m.CompraId)
            .OnDelete(DeleteBehavior.Restrict);

        // Reserva/liberación de stock por pedido. El índice único evita
        // duplicar el mismo movimiento si una transición se reintenta.
        builder.HasOne(m => m.Pedido)
            .WithMany()
            .HasForeignKey(m => m.PedidoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.ProductoId, m.Fecha });
        builder.HasIndex(m => m.Fecha);
        builder.HasIndex(m => m.CompraId);
        builder.HasIndex(m => new { m.CompraId, m.ProductoId }).IsUnique();
        builder.HasIndex(m => m.PedidoId);
        builder.HasIndex(m => new { m.PedidoId, m.ProductoId, m.Tipo }).IsUnique();
    }
}
