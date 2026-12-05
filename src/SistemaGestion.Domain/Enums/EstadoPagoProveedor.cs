namespace SistemaGestion.Domain.Enums;

/// <summary>
/// Estado de un pago a proveedor (Fase 3). Los pagos no se eliminan
/// físicamente: se anulan de forma lógica conservando el registro y el
/// motivo (AGENTS.md §57).
/// </summary>
public enum EstadoPagoProveedor
{
    /// <summary>Pago válido: reduce la deuda del proveedor.</summary>
    Registrado = 0,

    /// <summary>Pago anulado: se conserva para auditoría y no se computa.</summary>
    Anulado = 1,
}
