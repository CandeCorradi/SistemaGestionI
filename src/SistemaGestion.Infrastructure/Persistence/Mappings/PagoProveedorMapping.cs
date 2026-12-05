using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Infrastructure.Persistence.Mappings;

/// <summary>
/// Mapeo de pagos a proveedores (Fase 3). Separado de <c>Pagos</c> (pagos de
/// clientes). La anulación es lógica: el registro se conserva y sólo cambia
/// de estado (AGENTS.md §57).
/// </summary>
public sealed class PagoProveedorMapping : IEntityTypeConfiguration<PagoProveedor>
{
    public void Configure(EntityTypeBuilder<PagoProveedor> builder)
    {
        builder.ToTable("PagosProveedor");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Importe).HasPrecision(18, 2);

        builder.Property(p => p.FechaPago).IsRequired();

        builder.Property(p => p.Estado)
            .HasDefaultValue(EstadoPagoProveedor.Registrado)
            .IsConcurrencyToken();

        builder.Property(p => p.Referencia)
            .HasMaxLength(PagoProveedor.MaxReferenciaLength);

        builder.Property(p => p.Notas)
            .HasMaxLength(PagoProveedor.MaxNotasLength);

        builder.Property(p => p.MotivoAnulacion)
            .HasMaxLength(PagoProveedor.MaxMotivoAnulacionLength);

        builder.Property(p => p.ClaveIdempotencia)
            .HasMaxLength(PagoProveedor.MaxClaveIdempotenciaLength);

        builder.HasOne(p => p.Proveedor)
            .WithMany()
            .HasForeignKey(p => p.ProveedorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.Compra)
            .WithMany()
            .HasForeignKey(p => p.CompraId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.Usuario)
            .WithMany()
            .HasForeignKey(p => p.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.UsuarioAnulacion)
            .WithMany()
            .HasForeignKey(p => p.UsuarioAnulacionId)
            .OnDelete(DeleteBehavior.Restrict);

        // Evita duplicados por reintentos del cliente. Los NULL no colisionan
        // en PostgreSQL, por lo que la clave es opcional.
        builder.HasIndex(p => new { p.ProveedorId, p.ClaveIdempotencia }).IsUnique();

        builder.HasIndex(p => p.ProveedorId);
        builder.HasIndex(p => p.CompraId);
        builder.HasIndex(p => new { p.ProveedorId, p.FechaPago });
        builder.HasIndex(p => new { p.Estado, p.FechaPago });
        builder.HasIndex(p => p.UsuarioId);
    }
}
