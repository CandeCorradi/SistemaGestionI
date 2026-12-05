using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Domain.Entities;

/// <summary>
/// Registro inmutable de los cambios de estado de una compra (Fase 3).
/// Conserva estado anterior y nuevo, fecha UTC, usuario responsable y
/// comentario para reconstruir la trazabilidad (AGENTS.md §18).
/// </summary>
public sealed class CompraHistorial : EntityBase
{
    public int CompraId { get; private set; }

    /// <summary>Estado previo; null cuando el registro es la creación.</summary>
    public EstadoCompra? EstadoAnterior { get; private set; }

    public EstadoCompra EstadoNuevo { get; private set; }

    public DateTime FechaUtc { get; private set; }

    /// <summary>Usuario interno que ejecutó el cambio; null si es el sistema.</summary>
    public int? UsuarioId { get; private set; }

    public string? Comentario { get; private set; }

    public Compra? Compra { get; private set; }

    public Usuario? Usuario { get; private set; }

    private CompraHistorial()
    {
    }

    public static CompraHistorial Crear(
        int compraId,
        EstadoCompra? estadoAnterior,
        EstadoCompra estadoNuevo,
        DateTime fechaUtc,
        int? usuarioId = null,
        string? comentario = null)
    {
        if (compraId <= 0)
        {
            throw new ArgumentException("La compra es obligatoria.", nameof(compraId));
        }

        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha del historial debe estar en UTC (AGENTS.md §17).",
                nameof(fechaUtc));
        }

        if (estadoAnterior == estadoNuevo)
        {
            throw new ArgumentException(
                "El estado anterior y el nuevo deben ser distintos.",
                nameof(estadoNuevo));
        }

        if (usuarioId is <= 0)
        {
            throw new ArgumentException("El usuario no es válido.", nameof(usuarioId));
        }

        return new CompraHistorial
        {
            CompraId = compraId,
            EstadoAnterior = estadoAnterior,
            EstadoNuevo = estadoNuevo,
            FechaUtc = fechaUtc,
            UsuarioId = usuarioId,
            Comentario = NormalizarComentario(comentario),
        };
    }

    private static string? NormalizarComentario(string? comentario)
    {
        if (string.IsNullOrWhiteSpace(comentario))
        {
            return null;
        }

        var normalizado = comentario.Trim();
        return normalizado.Length > 500 ? normalizado[..500] : normalizado;
    }
}
