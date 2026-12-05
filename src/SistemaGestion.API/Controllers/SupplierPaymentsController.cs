using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaGestion.API.Authorization;
using SistemaGestion.Application.PagosProveedores;
using SistemaGestion.Application.PagosProveedores.Dtos;
using SistemaGestion.Domain.Authorization;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.API.Controllers;

/// <summary>
/// Pagos a proveedores y cuenta corriente (Fase 3). Los permisos son
/// independientes de PAGOS_* (pagos de clientes). La deuda se deriva de las
/// compras recibidas menos los pagos válidos; los sobrepagos se muestran
/// como saldo a favor.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/proveedores/{proveedorId:int}")]
public class SupplierPaymentsController : ControllerBase
{
    private readonly PagosProveedoresService _pagosService;

    public SupplierPaymentsController(PagosProveedoresService pagosService)
    {
        _pagosService = pagosService;
    }

    /// <summary>Pagos del proveedor, incluidos los anulados con su motivo.</summary>
    [HttpGet("pagos")]
    [RequirePermission(Permisos.ProveedoresPagosView)]
    [ProducesResponseType(typeof(IReadOnlyList<PagoProveedorDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagos(
        int proveedorId,
        CancellationToken cancellationToken)
    {
        var result = await _pagosService.GetPagosAsync(proveedorId, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>
    /// Registra un pago imputado a una compra del proveedor o a cuenta. Se
    /// admiten sobrepagos (saldo a favor).
    /// </summary>
    [HttpPost("pagos")]
    [RequirePermission(Permisos.ProveedoresPagosCreate)]
    [ProducesResponseType(typeof(PagoProveedorDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(
        int proveedorId,
        [FromBody] CreatePagoProveedorDto dto,
        CancellationToken cancellationToken)
    {
        var firebaseUid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _pagosService.RegisterAsync(
            firebaseUid ?? string.Empty, proveedorId, dto, cancellationToken);

        return ToHttpResult(
            result,
            pago => CreatedAtAction(nameof(GetPagos), new { proveedorId }, pago));
    }

    /// <summary>Anulación lógica de un pago con motivo obligatorio.</summary>
    [HttpPost("pagos/{pagoId:int}/anular")]
    [RequirePermission(Permisos.ProveedoresPagosCancel)]
    [ProducesResponseType(typeof(PagoProveedorDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Anular(
        int proveedorId,
        int pagoId,
        [FromBody] AnularPagoProveedorDto dto,
        CancellationToken cancellationToken)
    {
        var firebaseUid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await _pagosService.AnularAsync(
            firebaseUid ?? string.Empty, proveedorId, pagoId, dto, cancellationToken);

        return ToHttpResult(result, Ok);
    }

    /// <summary>
    /// Cuenta corriente: deuda, saldo a favor, compras, pagos e historial
    /// cronológico del proveedor.
    /// </summary>
    [HttpGet("cuenta-corriente")]
    [RequirePermission(Permisos.ProveedoresPagosView)]
    [ProducesResponseType(typeof(CuentaCorrienteProveedorDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCuentaCorriente(
        int proveedorId,
        CancellationToken cancellationToken)
    {
        var result = await _pagosService.GetCuentaCorrienteAsync(proveedorId, cancellationToken);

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
