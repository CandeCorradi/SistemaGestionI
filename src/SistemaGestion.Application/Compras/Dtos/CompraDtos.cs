using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Application.Compras.Dtos;

/// <summary>Línea de entrada para crear o editar una compra en borrador.</summary>
public sealed record CompraDetalleInputDto(
    int ProductoId,
    string? Descripcion,
    int Cantidad,
    decimal CostoUnitario);

/// <summary>
/// Alta de compra. La fecha es opcional: si no se informa se usa el reloj
/// del sistema. La compra nace en Borrador y no afecta stock ni deuda.
/// </summary>
public sealed record CreateCompraDto(
    int ProveedorId,
    DateTime? Fecha,
    string? Observaciones,
    List<CompraDetalleInputDto>? Detalles);

/// <summary>Edición de una compra en Borrador.</summary>
public sealed record UpdateCompraDto(
    int ProveedorId,
    DateTime? Fecha,
    string? Observaciones,
    List<CompraDetalleInputDto>? Detalles);

/// <summary>Cancelación de una compra (el motivo se conserva en el historial).</summary>
public sealed record CancelarCompraDto(string? Motivo);

/// <summary>Detalle histórico de una compra (snapshot comercial).</summary>
public sealed class CompraDetalleDto
{
    public int Id { get; init; }

    public int ProductoId { get; init; }

    public string? ProductoNombre { get; init; }

    public string? ProductoCodigoSku { get; init; }

    /// <summary>Descripción congelada al crear la compra (BR-071 aplicado a compras).</summary>
    public string Descripcion { get; init; } = string.Empty;

    public int Cantidad { get; init; }

    public decimal CostoUnitario { get; init; }

    public decimal Subtotal { get; init; }

    public static CompraDetalleDto From(CompraDetalle detalle) => new()
    {
        Id = detalle.Id,
        ProductoId = detalle.ProductoId,
        ProductoNombre = detalle.Producto?.Nombre,
        ProductoCodigoSku = detalle.Producto?.CodigoSku,
        Descripcion = detalle.Descripcion,
        Cantidad = detalle.Cantidad,
        CostoUnitario = detalle.CostoUnitario,
        Subtotal = detalle.Subtotal,
    };
}

/// <summary>Fila de listado de compras.</summary>
public sealed class CompraListDto
{
    public int Id { get; init; }

    public string Numero { get; init; } = string.Empty;

    public int ProveedorId { get; init; }

    public string? ProveedorNombre { get; init; }

    public DateTime Fecha { get; init; }

    public EstadoCompra Estado { get; init; }

    public decimal Total { get; init; }

    public DateTime? FechaRecepcion { get; init; }

    public static CompraListDto From(Compra compra) => new()
    {
        Id = compra.Id,
        Numero = compra.Numero,
        ProveedorId = compra.ProveedorId,
        ProveedorNombre = compra.Proveedor?.Nombre,
        Fecha = compra.Fecha,
        Estado = compra.Estado,
        Total = compra.Total,
        FechaRecepcion = compra.FechaRecepcion,
    };
}

/// <summary>Registro inmutable de una transición de estado de compra.</summary>
public sealed class CompraHistorialDto
{
    public int Id { get; init; }

    public EstadoCompra? EstadoAnterior { get; init; }

    public EstadoCompra EstadoNuevo { get; init; }

    public DateTime FechaUtc { get; init; }

    public int? UsuarioId { get; init; }

    public string? UsuarioNombre { get; init; }

    public string? Comentario { get; init; }

    public static CompraHistorialDto From(CompraHistorial historial) => new()
    {
        Id = historial.Id,
        EstadoAnterior = historial.EstadoAnterior,
        EstadoNuevo = historial.EstadoNuevo,
        FechaUtc = historial.FechaUtc,
        UsuarioId = historial.UsuarioId,
        UsuarioNombre = historial.Usuario is null
            ? null
            : $"{historial.Usuario.Nombre} {historial.Usuario.Apellido}".Trim(),
        Comentario = historial.Comentario,
    };
}

/// <summary>Detalle completo de una compra.</summary>
public sealed class CompraDto
{
    public int Id { get; init; }

    public string Numero { get; init; } = string.Empty;

    public int ProveedorId { get; init; }

    public string? ProveedorNombre { get; init; }

    public int UsuarioId { get; init; }

    public string? UsuarioNombre { get; init; }

    public DateTime Fecha { get; init; }

    public EstadoCompra Estado { get; init; }

    public string? Observaciones { get; init; }

    public decimal Total { get; init; }

    public decimal TotalPagado { get; init; }

    /// <summary>Saldo pendiente de esta compra (nunca negativo).</summary>
    public decimal Saldo { get; init; }

    public DateTime FechaCreacion { get; init; }

    public DateTime? FechaConfirmacion { get; init; }

    public DateTime? FechaRecepcion { get; init; }

    public DateTime? FechaCancelacion { get; init; }

    public string? MotivoCancelacion { get; init; }

    public IReadOnlyList<CompraDetalleDto> Detalles { get; init; } = Array.Empty<CompraDetalleDto>();

    public IReadOnlyList<CompraHistorialDto> Historial { get; init; } = Array.Empty<CompraHistorialDto>();

    public static CompraDto From(Compra compra, decimal totalPagado = 0m) => new()
    {
        Id = compra.Id,
        Numero = compra.Numero,
        ProveedorId = compra.ProveedorId,
        ProveedorNombre = compra.Proveedor?.Nombre,
        UsuarioId = compra.UsuarioId,
        UsuarioNombre = compra.Usuario is null
            ? null
            : $"{compra.Usuario.Nombre} {compra.Usuario.Apellido}".Trim(),
        Fecha = compra.Fecha,
        Estado = compra.Estado,
        Observaciones = compra.Observaciones,
        Total = compra.Total,
        TotalPagado = totalPagado,
        Saldo = Math.Max(0m, compra.Total - totalPagado),
        FechaCreacion = compra.FechaCreacion,
        FechaConfirmacion = compra.FechaConfirmacion,
        FechaRecepcion = compra.FechaRecepcion,
        FechaCancelacion = compra.FechaCancelacion,
        MotivoCancelacion = compra.MotivoCancelacion,
        Detalles = compra.Detalles.Select(CompraDetalleDto.From).ToList(),
        Historial = compra.Historial
            .OrderBy(h => h.FechaUtc)
            .ThenBy(h => h.Id)
            .Select(CompraHistorialDto.From)
            .ToList(),
    };
}
