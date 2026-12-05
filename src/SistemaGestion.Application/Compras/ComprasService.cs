using Microsoft.Extensions.Logging;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Application.Compras.Dtos;
using SistemaGestion.Domain.Common;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.Application.Compras;

/// <summary>
/// Casos de uso de compras a proveedor (Fase 3, functional-spec §7A).
///
/// Reglas clave:
/// - La compra nace en Borrador y sólo es editable en ese estado.
/// - Confirmar no mueve stock ni genera deuda.
/// - Recibir es atómico e idempotente y genera el ingreso de stock.
/// - Sólo las compras Recibidas generan deuda.
/// - Recibida y Cancelada son finales.
/// </summary>
public sealed class ComprasService
{
    public const int MaxPageSize = 100;

    public const int DefaultPageSize = 20;

    private readonly ICompraRepository _compras;

    private readonly IProveedorRepository _proveedores;

    private readonly IProductoRepository _productos;

    private readonly IUsuarioRepository _usuarios;

    private readonly IPagoProveedorRepository _pagosProveedor;

    private readonly ITimeProvider _clock;

    private readonly ILogger<ComprasService>? _logger;

    public ComprasService(
        ICompraRepository compras,
        IProveedorRepository proveedores,
        IProductoRepository productos,
        IUsuarioRepository usuarios,
        IPagoProveedorRepository pagosProveedor,
        ITimeProvider clock,
        ILogger<ComprasService>? logger = null)
    {
        _compras = compras;
        _proveedores = proveedores;
        _productos = productos;
        _usuarios = usuarios;
        _pagosProveedor = pagosProveedor;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<PagedResult<CompraListDto>>> GetListAsync(
        int page,
        int pageSize,
        int? proveedorId,
        EstadoCompra? estado,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? search,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        if (proveedorId is <= 0)
        {
            return Error.Validation("El proveedor indicado no es válido.");
        }

        if (estado.HasValue && !Enum.IsDefined(estado.Value))
        {
            return Error.Validation("El estado de compra indicado no es válido.");
        }

        if (dateFrom.HasValue && dateTo.HasValue && dateFrom.Value.Date > dateTo.Value.Date)
        {
            return Error.Validation(
                "El rango de fechas no es válido: el inicio no puede ser posterior al fin.");
        }

        var paged = await _compras.GetPagedAsync(
            page, pageSize, proveedorId, estado, dateFrom, dateTo, search, cancellationToken);

        return new PagedResult<CompraListDto>
        {
            Items = paged.Items.Select(CompraListDto.From).ToList(),
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalItems = paged.TotalItems,
        };
    }

    public async Task<Result<CompraDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var compra = await _compras.GetByIdAsync(id, cancellationToken);
        if (compra is null)
        {
            return Error.NotFound($"La compra {id} no existe.");
        }

        var totalPagado = await _pagosProveedor.GetTotalPagadoCompraAsync(id, cancellationToken);
        return CompraDto.From(compra, totalPagado);
    }

    public async Task<Result<CompraDto>> CreateAsync(
        string firebaseUid,
        CreateCompraDto dto,
        CancellationToken cancellationToken = default)
    {
        var usuario = await GetUsuarioAsync(firebaseUid, cancellationToken);
        if (usuario is null)
        {
            return Error.NotFound("No hay usuario interno activo asociado al token.");
        }

        var proveedor = await _proveedores.GetByIdAsync(dto.ProveedorId, cancellationToken);
        if (proveedor is null)
        {
            return Error.NotFound($"El proveedor {dto.ProveedorId} no existe.");
        }

        if (!proveedor.Activo)
        {
            return Error.Conflict(
                "No se puede registrar una compra para un proveedor desactivado.");
        }

        var detalles = await ValidarDetallesAsync(dto.Detalles, cancellationToken);
        if (detalles.IsFailure)
        {
            return detalles.Error;
        }

        Compra compra;
        try
        {
            compra = Compra.Crear(
                dto.ProveedorId,
                usuario.Id,
                NormalizarFecha(dto.Fecha, _clock.UtcNow),
                _clock.UtcNow,
                dto.Observaciones,
                detalles.Value);
        }
        catch (ArgumentException ex)
        {
            return Error.Validation(ex.Message);
        }

        await _compras.AddAsync(compra, cancellationToken);

        _logger?.LogInformation(
            "COMPRA_CREATED: compra {CompraId} ({Numero}) del proveedor {ProveedorId} por {Total:0.00}.",
            compra.Id,
            compra.Numero,
            compra.ProveedorId,
            compra.Total);

        return await GetByIdAsync(compra.Id, cancellationToken);
    }

    public async Task<Result<CompraDto>> UpdateAsync(
        int id,
        UpdateCompraDto dto,
        CancellationToken cancellationToken = default)
    {
        var compra = await _compras.GetByIdForUpdateAsync(id, cancellationToken);
        if (compra is null)
        {
            return Error.NotFound($"La compra {id} no existe.");
        }

        if (compra.Estado != EstadoCompra.Borrador)
        {
            return Error.Conflict(
                $"Sólo se puede editar una compra en Borrador; estado actual: {compra.Estado}.");
        }

        var proveedor = await _proveedores.GetByIdAsync(dto.ProveedorId, cancellationToken);
        if (proveedor is null)
        {
            return Error.NotFound($"El proveedor {dto.ProveedorId} no existe.");
        }

        if (!proveedor.Activo)
        {
            return Error.Conflict(
                "No se puede asignar un proveedor desactivado a la compra.");
        }

        var detalles = await ValidarDetallesAsync(dto.Detalles, cancellationToken);
        if (detalles.IsFailure)
        {
            return detalles.Error;
        }

        try
        {
            compra.ActualizarBorrador(
                dto.ProveedorId,
                NormalizarFecha(dto.Fecha, compra.Fecha),
                dto.Observaciones,
                detalles.Value);

            await _compras.UpdateAsync(compra, cancellationToken);
        }
        catch (ArgumentException ex)
        {
            return Error.Validation(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Error.Conflict(ex.Message);
        }

        _logger?.LogInformation(
            "COMPRA_UPDATED: compra {CompraId} ({Numero}) actualizada.", compra.Id, compra.Numero);

        return await GetByIdAsync(compra.Id, cancellationToken);
    }

    public async Task<Result<CompraDto>> ConfirmarAsync(
        string firebaseUid,
        int id,
        CancellationToken cancellationToken = default)
    {
        var usuario = await GetUsuarioAsync(firebaseUid, cancellationToken);
        if (usuario is null)
        {
            return Error.NotFound("No hay usuario interno activo asociado al token.");
        }

        var compra = await _compras.GetByIdForUpdateAsync(id, cancellationToken);
        if (compra is null)
        {
            return Error.NotFound($"La compra {id} no existe.");
        }

        if (compra.Estado != EstadoCompra.Borrador)
        {
            return Error.Conflict(
                $"Sólo las compras en Borrador pueden confirmarse; estado actual: {compra.Estado}.");
        }

        try
        {
            var fecha = _clock.UtcNow;
            compra.Confirmar(fecha);
            compra.Historial.Add(CompraHistorial.Crear(
                compra.Id,
                EstadoCompra.Borrador,
                EstadoCompra.Confirmada,
                fecha,
                usuario.Id,
                "Compra confirmada."));

            await _compras.UpdateAsync(compra, cancellationToken);
        }
        catch (ArgumentException ex)
        {
            return Error.Validation(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Error.Conflict(ex.Message);
        }

        _logger?.LogInformation(
            "COMPRA_CONFIRMED: compra {CompraId} ({Numero}) confirmada.", compra.Id, compra.Numero);

        return await GetByIdAsync(compra.Id, cancellationToken);
    }

    /// <summary>
    /// Recibe la mercadería: ingreso de stock atómico e idempotente. Si la
    /// compra ya estaba recibida no se duplican movimientos ni deuda.
    /// </summary>
    public async Task<Result<CompraDto>> RecibirAsync(
        string firebaseUid,
        int id,
        CancellationToken cancellationToken = default)
    {
        var usuario = await GetUsuarioAsync(firebaseUid, cancellationToken);
        if (usuario is null)
        {
            return Error.NotFound("No hay usuario interno activo asociado al token.");
        }

        var compra = await _compras.GetByIdAsync(id, cancellationToken);
        if (compra is null)
        {
            return Error.NotFound($"La compra {id} no existe.");
        }

        if (compra.Estado == EstadoCompra.Recibida)
        {
            // Idempotencia: un reintento del cliente no duplica stock.
            _logger?.LogInformation(
                "COMPRA_RECEIPT_IDEMPOTENT: compra {CompraId} ya estaba recibida.", compra.Id);
            return await GetByIdAsync(compra.Id, cancellationToken);
        }

        if (compra.Estado != EstadoCompra.Confirmada)
        {
            return Error.Conflict(
                $"Sólo las compras Confirmadas pueden recibirse; estado actual: {compra.Estado}.");
        }

        var resultado = await _compras.RecibirAsync(
            id, usuario.Id, _clock.UtcNow, cancellationToken);

        switch (resultado)
        {
            case RecepcionCompraResultado.NoEncontrada:
                return Error.NotFound($"La compra {id} no existe.");
            case RecepcionCompraResultado.EstadoInvalido:
                return Error.Conflict(
                    "La compra cambió de estado y ya no puede recibirse. Volvé a consultarla.");
            case RecepcionCompraResultado.ConflictoStock:
                return Error.Conflict(
                    "El stock de uno o más productos cambió durante la recepción. " +
                    "No se aplicó ningún cambio; volvé a intentar.");
            case RecepcionCompraResultado.YaRecibida:
                _logger?.LogInformation(
                    "COMPRA_RECEIPT_IDEMPOTENT: compra {CompraId} ya estaba recibida.", id);
                break;
            default:
                _logger?.LogInformation(
                    "COMPRA_RECEIVED: compra {CompraId} recibida con ingreso de stock.", id);
                break;
        }

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task<Result<CompraDto>> CancelarAsync(
        string firebaseUid,
        int id,
        CancelarCompraDto dto,
        CancellationToken cancellationToken = default)
    {
        var usuario = await GetUsuarioAsync(firebaseUid, cancellationToken);
        if (usuario is null)
        {
            return Error.NotFound("No hay usuario interno activo asociado al token.");
        }

        var compra = await _compras.GetByIdForUpdateAsync(id, cancellationToken);
        if (compra is null)
        {
            return Error.NotFound($"La compra {id} no existe.");
        }

        if (compra.Estado is EstadoCompra.Recibida or EstadoCompra.Cancelada)
        {
            return Error.Conflict(
                $"La compra está {compra.Estado} y no puede cancelarse.");
        }

        try
        {
            var fecha = _clock.UtcNow;
            var estadoAnterior = compra.Estado;
            compra.Cancelar(dto.Motivo, fecha);
            compra.Historial.Add(CompraHistorial.Crear(
                compra.Id,
                estadoAnterior,
                EstadoCompra.Cancelada,
                fecha,
                usuario.Id,
                dto.Motivo));

            await _compras.UpdateAsync(compra, cancellationToken);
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
            "COMPRA_CANCELLED: compra {CompraId} ({Numero}) cancelada.", compra.Id, compra.Numero);

        return await GetByIdAsync(compra.Id, cancellationToken);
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

    private async Task<Result<IReadOnlyList<CompraDetalleDatos>>> ValidarDetallesAsync(
        List<CompraDetalleInputDto>? detalles,
        CancellationToken cancellationToken)
    {
        if (detalles is null || detalles.Count == 0)
        {
            return Error.Validation("La compra debe tener al menos un detalle.");
        }

        var resultado = new List<CompraDetalleDatos>(detalles.Count);
        foreach (var detalle in detalles)
        {
            if (detalle.ProductoId <= 0)
            {
                return Error.Validation("Cada detalle debe indicar un producto válido.");
            }

            var producto = await _productos.GetByIdAsync(detalle.ProductoId, cancellationToken);
            if (producto is null)
            {
                return Error.NotFound($"El producto {detalle.ProductoId} no existe.");
            }

            if (!producto.Activo)
            {
                return Error.Conflict(
                    $"El producto {producto.CodigoSku} está desactivado y no puede comprarse.");
            }

            var descripcion = string.IsNullOrWhiteSpace(detalle.Descripcion)
                ? producto.Nombre
                : detalle.Descripcion;

            resultado.Add(new CompraDetalleDatos(
                detalle.ProductoId,
                descripcion,
                detalle.Cantidad,
                detalle.CostoUnitario));
        }

        return resultado;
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
}
