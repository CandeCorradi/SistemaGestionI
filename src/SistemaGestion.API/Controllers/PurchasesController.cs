using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaGestion.API.Authorization;
using SistemaGestion.Application.Compras;
using SistemaGestion.Application.Compras.Dtos;
using SistemaGestion.Domain.Authorization;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.API.Controllers;

/// <summary>
/// Compras a proveedor (Fase 3, functional-spec §7A). La compra nace en
/// Borrador, se confirma sin mover stock y sólo al recibirse genera ingreso
/// de inventario y deuda con el proveedor. La recepción es atómica e
/// idempotente.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/compras")]
public class PurchasesController : ControllerBase
{
    private readonly ComprasService _comprasService;

    public PurchasesController(ComprasService comprasService)
    {
        _comprasService = comprasService;
    }

    /// <summary>Lista compras con filtros de proveedor, estado y fechas.</summary>
    [HttpGet]
    [RequirePermission(Permisos.ComprasView)]
    [ProducesResponseType(typeof(PagedResult<CompraListDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetList(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = ComprasService.DefaultPageSize,
        [FromQuery] int? proveedorId = null,
        [FromQuery] EstadoCompra? estado = null,
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _comprasService.GetListAsync(
            page, pageSize, proveedorId, estado, dateFrom, dateTo, search, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>Detalle de una compra con snapshot, historial y saldo.</summary>
    [HttpGet("{id:int}")]
    [RequirePermission(Permisos.ComprasView)]
    [ProducesResponseType(typeof(CompraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken)
    {
        var result = await _comprasService.GetByIdAsync(id, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>Crea una compra en estado Borrador.</summary>
    [HttpPost]
    [RequirePermission(Permisos.ComprasCreate)]
    [ProducesResponseType(typeof(CompraDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateCompraDto dto,
        CancellationToken cancellationToken)
    {
        var firebaseUid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _comprasService.CreateAsync(
            firebaseUid ?? string.Empty, dto, cancellationToken);

        return ToHttpResult(
            result,
            compra => CreatedAtAction(nameof(GetById), new { id = compra.Id }, compra));
    }

    /// <summary>Edita una compra en Borrador (proveedor, fecha, detalles).</summary>
    [HttpPut("{id:int}")]
    [RequirePermission(Permisos.ComprasUpdate)]
    [ProducesResponseType(typeof(CompraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateCompraDto dto,
        CancellationToken cancellationToken)
    {
        var result = await _comprasService.UpdateAsync(id, dto, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>Borrador → Confirmada. No mueve stock ni genera deuda.</summary>
    [HttpPost("{id:int}/confirmar")]
    [RequirePermission(Permisos.ComprasConfirm)]
    [ProducesResponseType(typeof(CompraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirmar(int id, CancellationToken cancellationToken)
    {
        var firebaseUid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _comprasService.ConfirmarAsync(
            firebaseUid ?? string.Empty, id, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>
    /// Confirmada → Recibida. Ingresa stock en una transacción y es
    /// idempotente ante reintentos.
    /// </summary>
    [HttpPost("{id:int}/recibir")]
    [RequirePermission(Permisos.ComprasReceive)]
    [ProducesResponseType(typeof(CompraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Recibir(int id, CancellationToken cancellationToken)
    {
        var firebaseUid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _comprasService.RecibirAsync(
            firebaseUid ?? string.Empty, id, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>Borrador/Confirmada → Cancelada. Una compra recibida no se cancela.</summary>
    [HttpPost("{id:int}/cancelar")]
    [RequirePermission(Permisos.ComprasCancel)]
    [ProducesResponseType(typeof(CompraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancelar(
        int id,
        [FromBody] CancelarCompraDto dto,
        CancellationToken cancellationToken)
    {
        var firebaseUid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _comprasService.CancelarAsync(
            firebaseUid ?? string.Empty, id, dto, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    private IActionResult ToHttpResult<T>(Result<T> result, Func<T, IActionResult> onSuccess)
    {
        if (result.IsSuccess)
        {
            return onSuccess(result.Value);
        }

        var problem = new ProblemDetails
        {
            Title = result.Error.Code,
            Detail = result.Error.Description,
            Status = result.Error.Code switch
            {
                "Validation.Error" => StatusCodes.Status400BadRequest,
                "NotFound.Error" => StatusCodes.Status404NotFound,
                "Conflict.Error" => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status500InternalServerError,
            },
            Instance = HttpContext.Request.Path,
        };

        return StatusCode(problem.Status.Value, problem);
    }
}
