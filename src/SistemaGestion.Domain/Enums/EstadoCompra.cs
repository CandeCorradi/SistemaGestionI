namespace SistemaGestion.Domain.Enums;

/// <summary>
/// Ciclo de vida de una compra a proveedor (Fase 3, functional-spec §7A).
/// Las transiciones permitidas son:
/// Borrador → Confirmada, Borrador → Cancelada,
/// Confirmada → Recibida y Confirmada → Cancelada.
/// Recibida y Cancelada son estados finales: no se reabren ni se editan
/// mediante las operaciones normales.
/// </summary>
public enum EstadoCompra
{
    /// <summary>Compra editable; no afecta stock ni deuda.</summary>
    Borrador = 0,

    /// <summary>Compra confirmada con el proveedor; todavía no ingresó mercadería.</summary>
    Confirmada = 1,

    /// <summary>Mercadería recibida: genera deuda e ingresos de stock (una sola vez).</summary>
    Recibida = 2,

    /// <summary>Compra anulada antes de recibirse; no afecta stock ni deuda.</summary>
    Cancelada = 3,
}
