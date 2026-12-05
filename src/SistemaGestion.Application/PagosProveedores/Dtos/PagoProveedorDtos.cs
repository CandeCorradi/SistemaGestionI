using SistemaGestion.Application.Compras.Dtos;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Application.PagosProveedores.Dtos;

/// <summary>
/// Registro de un pago a proveedor. <c>CompraId</c> null = pago a cuenta.
/// </summary>
public sealed record CreatePagoProveedorDto(
    int? CompraId,
    decimal Importe,
    DateTime? FechaPago,
    MetodoPago Metodo,
    string? Referencia,
    string? Notas,
    string? ClaveIdempotencia);

/// <summary>Anulación lógica de un pago; el motivo es obligatorio.</summary>
public sealed record AnularPagoProveedorDto(string? Motivo);

/// <summary>Pago a proveedor expuesto por la API.</summary>
public sealed class PagoProveedorDto
{
    public int Id { get; init; }

    public int ProveedorId { get; init; }

    public string? ProveedorNombre { get; init; }

    public int? CompraId { get; init; }

    public string? CompraNumero { get; init; }

    public DateTime FechaPago { get; init; }

    public decimal Importe { get; init; }

    public MetodoPago Metodo { get; init; }

    public string? Referencia { get; init; }

    public string? Notas { get; init; }

    public int UsuarioId { get; init; }

    public string? UsuarioNombre { get; init; }

    public EstadoPagoProveedor Estado { get; init; }

    public string? MotivoAnulacion { get; init; }

    public DateTime? FechaAnulacion { get; init; }

    public string? UsuarioAnulacionNombre { get; init; }

    public static PagoProveedorDto From(PagoProveedor pago) => new()
    {
        Id = pago.Id,
        ProveedorId = pago.ProveedorId,
        ProveedorNombre = pago.Proveedor?.Nombre,
        CompraId = pago.CompraId,
        CompraNumero = pago.Compra?.Numero,
        FechaPago = pago.FechaPago,
        Importe = pago.Importe,
        Metodo = pago.Metodo,
        Referencia = pago.Referencia,
        Notas = pago.Notas,
        UsuarioId = pago.UsuarioId,
        UsuarioNombre = pago.Usuario is null
            ? null
            : $"{pago.Usuario.Nombre} {pago.Usuario.Apellido}".Trim(),
        Estado = pago.Estado,
        MotivoAnulacion = pago.MotivoAnulacion,
        FechaAnulacion = pago.FechaAnulacion,
        UsuarioAnulacionNombre = pago.UsuarioAnulacion is null
            ? null
            : $"{pago.UsuarioAnulacion.Nombre} {pago.UsuarioAnulacion.Apellido}".Trim(),
    };
}

/// <summary>
/// Movimiento del historial cronológico de la cuenta corriente. Los cargos
/// son compras recibidas y los abonos son pagos válidos.
/// </summary>
public sealed class MovimientoCuentaProveedorDto
{
    public DateTime Fecha { get; init; }

    /// <summary>"Compra" o "Pago".</summary>
    public string Tipo { get; init; } = string.Empty;

    public string Descripcion { get; init; } = string.Empty;

    public string? Referencia { get; init; }

    public decimal Debe { get; init; }

    public decimal Haber { get; init; }

    public decimal SaldoAcumulado { get; init; }
}

/// <summary>
/// Cuenta corriente del proveedor: deuda derivada de compras recibidas,
/// pagos válidos, saldo a favor y movimientos cronológicos. La deuda no se
/// almacena: siempre se calcula por backend (AGENTS.md §16).
/// </summary>
public sealed class CuentaCorrienteProveedorDto
{
    public int ProveedorId { get; init; }

    public string ProveedorNombre { get; init; } = string.Empty;

    public bool Activo { get; init; }

    public decimal TotalComprasRecibidas { get; init; }

    public decimal TotalPagado { get; init; }

    /// <summary>Deuda pendiente (nunca negativa).</summary>
    public decimal Deuda { get; init; }

    /// <summary>Saldo a favor por sobrepago (nunca negativo).</summary>
    public decimal SaldoAFavor { get; init; }

    public IReadOnlyList<CompraListDto> Compras { get; init; } = Array.Empty<CompraListDto>();

    public IReadOnlyList<PagoProveedorDto> Pagos { get; init; } = Array.Empty<PagoProveedorDto>();

    public IReadOnlyList<MovimientoCuentaProveedorDto> Historial { get; init; } =
        Array.Empty<MovimientoCuentaProveedorDto>();
}
