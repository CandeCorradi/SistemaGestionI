using Microsoft.Extensions.Logging;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Application.Compras.Dtos;
using SistemaGestion.Application.PagosProveedores.Dtos;
using SistemaGestion.Domain.Common;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.Application.PagosProveedores;

/// <summary>
/// Casos de uso de pagos a proveedores y cuenta corriente (Fase 3).
///
/// La deuda se deriva siempre de las compras Recibidas menos los pagos
/// válidos (nunca se almacena un saldo mutable). Los sobrepagos se exponen
/// como saldo a favor. Los pagos se anulan lógicamente conservando su
/// historial (AGENTS.md §18/§57).
/// </summary>
public sealed class PagosProveedoresService
{
    private readonly IPagoProveedorRepository _pagos;

    private readonly ICompraRepository _compras;

    private readonly IProveedorRepository _proveedores;

    private readonly IUsuarioRepository _usuarios;

    private readonly ITimeProvider _clock;

    private readonly ILogger<PagosProveedoresService>? _logger;

    public PagosProveedoresService(
        IPagoProveedorRepository pagos,
        ICompraRepository compras,
        IProveedorRepository proveedores,
        IUsuarioRepository usuarios,
        ITimeProvider clock,
        ILogger<PagosProveedoresService>? logger = null)
    {
        _pagos = pagos;
        _compras = compras;
        _proveedores = proveedores;
        _usuarios = usuarios;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Registra un pago a proveedor, imputado a una compra del mismo
    /// proveedor o a cuenta. Se permiten sobrepagos (saldo a favor).
    /// </summary>
    public async Task<Result<PagoProveedorDto>> RegisterAsync(
        string firebaseUid,
        int proveedorId,
        CreatePagoProveedorDto dto,
        CancellationToken cancellationToken = default)
    {
        if (proveedorId <= 0)
        {
            return Error.Validation("El proveedor indicado no es válido.");
        }

        if (!Enum.IsDefined(dto.Metodo))
        {
            return Error.Validation(
                $"El método de pago '{(int)dto.Metodo}' no es un método válido.");
        }

        var proveedor = await _proveedores.GetByIdAsync(proveedorId, cancellationToken);
        if (proveedor is null)
        {
            return Error.NotFound($"El proveedor {proveedorId} no existe.");
        }

        var usuario = await GetUsuarioAsync(firebaseUid, cancellationToken);
        if (usuario is null)
        {
            return Error.NotFound("No hay usuario interno activo asociado al token.");
        }

        if (dto.CompraId.HasValue)
        {
            var compra = await _compras.GetByIdAsync(dto.CompraId.Value, cancellationToken);
            if (compra is null)
            {
                return Error.NotFound($"La compra {dto.CompraId.Value} no existe.");
            }

            if (compra.ProveedorId != proveedorId)
            {
                return Error.Conflict(
                    "La compra indicada no pertenece al proveedor del pago.");
            }

            if (compra.Estado == EstadoCompra.Cancelada)
            {
                return Error.Conflict(
                    "No se pueden registrar pagos imputados a una compra cancelada.");
            }
        }

        if (!string.IsNullOrWhiteSpace(dto.ClaveIdempotencia)
            && await _pagos.ClaveExisteAsync(
                proveedorId, dto.ClaveIdempotencia.Trim(), cancellationToken))
        {
            return Error.Conflict(
                "Ya existe un pago registrado con la misma clave de idempotencia.");
        }

        PagoProveedor pago;
        try
        {
            pago = PagoProveedor.Crear(
                proveedorId,
                dto.CompraId,
                dto.Importe,
                NormalizarFecha(dto.FechaPago, _clock.UtcNow),
                dto.Metodo,
                dto.Referencia,
                dto.Notas,
                usuario.Id,
                dto.ClaveIdempotencia);
        }
        catch (ArgumentException ex)
        {
            return Error.Validation(ex.Message);
        }

        try
        {
            await _pagos.AddAsync(pago, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Error.Conflict(ex.Message);
        }

        _logger?.LogInformation(
            "SUPPLIER_PAYMENT_REGISTERED: pago {PagoId} de {Importe:0.00} al proveedor " +
            "{ProveedorId} (compra {CompraId}).",
            pago.Id,
            pago.Importe,
            proveedorId,
            pago.CompraId);

        var creado = await _pagos.GetByIdAsync(pago.Id, cancellationToken);
        return creado is null
            ? PagoProveedorDto.From(pago)
            : PagoProveedorDto.From(creado);
    }

    /// <summary>
    /// Anula lógicamente un pago con motivo obligatorio. El pago deja de
    /// computar en la deuda pero permanece consultable.
    /// </summary>
    public async Task<Result<PagoProveedorDto>> AnularAsync(
        string firebaseUid,
        int proveedorId,
        int pagoId,
        AnularPagoProveedorDto dto,
        CancellationToken cancellationToken = default)
    {
        if (proveedorId <= 0 || pagoId <= 0)
        {
            return Error.Validation("Los identificadores indicados no son válidos.");
        }

        if (string.IsNullOrWhiteSpace(dto.Motivo))
        {
            return Error.Validation("El motivo de anulación es obligatorio.");
        }

        var usuario = await GetUsuarioAsync(firebaseUid, cancellationToken);
        if (usuario is null)
        {
            return Error.NotFound("No hay usuario interno activo asociado al token.");
        }

        var pago = await _pagos.GetByIdForUpdateAsync(pagoId, cancellationToken);
        if (pago is null || pago.ProveedorId != proveedorId)
        {
            // Aislamiento: un pago de otro proveedor se comporta como inexistente.
            return Error.NotFound($"El pago {pagoId} no existe para el proveedor {proveedorId}.");
        }

        if (pago.Estado == EstadoPagoProveedor.Anulado)
        {
            return Error.Conflict("El pago ya está anulado.");
        }

        try
        {
            pago.Anular(dto.Motivo, _clock.UtcNow, usuario.Id);
            await _pagos.UpdateAsync(pago, cancellationToken);
        }
        catch (ArgumentException ex)
        {
            return Error.Validation(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Error.Conflict(ex.Message);
        }

        _logger?.LogWarning(
            "SUPPLIER_PAYMENT_CANCELLED: pago {PagoId} del proveedor {ProveedorId} anulado.",
            pago.Id,
            proveedorId);

        var actualizado = await _pagos.GetByIdAsync(pagoId, cancellationToken);
        return actualizado is null
            ? PagoProveedorDto.From(pago)
            : PagoProveedorDto.From(actualizado);
    }

    public async Task<Result<IReadOnlyList<PagoProveedorDto>>> GetPagosAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
    {
        if (proveedorId <= 0)
        {
            return Error.Validation("El proveedor indicado no es válido.");
        }

        var proveedor = await _proveedores.GetByIdAsync(proveedorId, cancellationToken);
        if (proveedor is null)
        {
            return Error.NotFound($"El proveedor {proveedorId} no existe.");
        }

        var pagos = await _pagos.GetByProveedorAsync(proveedorId, cancellationToken);
        return pagos.Select(PagoProveedorDto.From).ToList();
    }

    /// <summary>
    /// Cuenta corriente completa del proveedor: deuda, saldo a favor,
    /// compras, pagos (incluidos anulados) e historial cronológico.
    /// </summary>
    public async Task<Result<CuentaCorrienteProveedorDto>> GetCuentaCorrienteAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
    {
        if (proveedorId <= 0)
        {
            return Error.Validation("El proveedor indicado no es válido.");
        }

        var proveedor = await _proveedores.GetByIdAsync(proveedorId, cancellationToken);
        if (proveedor is null)
        {
            return Error.NotFound($"El proveedor {proveedorId} no existe.");
        }

        var compras = await _compras.GetByProveedorAsync(proveedorId, cancellationToken);
        var pagos = await _pagos.GetByProveedorAsync(proveedorId, cancellationToken);
        var totalRecibido = await _compras.GetTotalRecibidoAsync(proveedorId, cancellationToken);
        var totalPagado = await _pagos.GetTotalPagadoAsync(proveedorId, cancellationToken);

        var saldo = totalRecibido - totalPagado;

        return new CuentaCorrienteProveedorDto
        {
            ProveedorId = proveedor.Id,
            ProveedorNombre = proveedor.Nombre,
            Activo = proveedor.Activo,
            TotalComprasRecibidas = totalRecibido,
            TotalPagado = totalPagado,
            Deuda = saldo > 0m ? saldo : 0m,
            SaldoAFavor = saldo < 0m ? -saldo : 0m,
            Compras = compras.Select(CompraListDto.From).ToList(),
            Pagos = pagos.Select(PagoProveedorDto.From).ToList(),
            Historial = ConstruirHistorial(compras, pagos),
        };
    }

    private static IReadOnlyList<MovimientoCuentaProveedorDto> ConstruirHistorial(
        IReadOnlyList<Compra> compras,
        IReadOnlyList<PagoProveedor> pagos)
    {
        var movimientos = new List<EventoCuenta>();

        foreach (var compra in compras.Where(c => c.Estado == EstadoCompra.Recibida))
        {
            movimientos.Add(new EventoCuenta(
                compra.FechaRecepcion ?? compra.Fecha,
                compra.Id,
                "Compra",
                $"Compra {compra.Numero}",
                compra.Numero,
                Debe: compra.Total,
                Haber: 0m));
        }

        foreach (var pago in pagos.Where(p => p.Estado == EstadoPagoProveedor.Registrado))
        {
            movimientos.Add(new EventoCuenta(
                pago.FechaPago,
                pago.Id,
                "Pago",
                pago.Compra is null
                    ? "Pago a cuenta"
                    : $"Pago de compra {pago.Compra.Numero}",
                pago.Compra?.Numero ?? pago.Referencia,
                Debe: 0m,
                Haber: pago.Importe));
        }

        var resultado = new List<MovimientoCuentaProveedorDto>(movimientos.Count);
        var acumulado = 0m;
        foreach (var movimiento in movimientos
            .OrderBy(m => m.Fecha)
            .ThenBy(m => m.Tipo == "Compra" ? 0 : 1)
            .ThenBy(m => m.Id))
        {
            acumulado += movimiento.Debe - movimiento.Haber;
            resultado.Add(new MovimientoCuentaProveedorDto
            {
                Fecha = movimiento.Fecha,
                Tipo = movimiento.Tipo,
                Descripcion = movimiento.Descripcion,
                Referencia = movimiento.Referencia,
                Debe = movimiento.Debe,
                Haber = movimiento.Haber,
                SaldoAcumulado = acumulado,
            });
        }

        return resultado;
    }

    private async Task<Usuario?> GetUsuarioAsync(
        string firebaseUid,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(firebaseUid))
        {
            return null;
        }

        var usuario = await _usuarios.GetByFirebaseUidAsync(firebaseUid, cancellationToken);
        return usuario is { Activo: true } ? usuario : null;
    }

    private static DateTime NormalizarFecha(DateTime? fecha, DateTime porDefecto)
    {
        if (!fecha.HasValue)
        {
            return porDefecto.Kind == DateTimeKind.Utc
                ? porDefecto
                : porDefecto.ToUniversalTime();
        }

        var valor = fecha.Value;
        return valor.Kind switch
        {
            DateTimeKind.Utc => valor,
            DateTimeKind.Local => valor.ToUniversalTime(),
            _ => DateTime.SpecifyKind(valor, DateTimeKind.Utc),
        };
    }

    private sealed record EventoCuenta(
        DateTime Fecha,
        int Id,
        string Tipo,
        string Descripcion,
        string? Referencia,
        decimal Debe,
        decimal Haber);
}
