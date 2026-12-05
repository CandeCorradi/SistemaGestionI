namespace SistemaGestion.Domain.Entities;

/// <summary>
/// Detalle de una compra a proveedor (Fase 3). Guarda un snapshot histórico
/// de la descripción y del costo unitario: los cambios posteriores del
/// producto no modifican compras ya registradas (BR-071 aplicado a compras).
/// La cantidad es entera porque impacta directamente en
/// <see cref="Producto.StockActual"/>; los importes usan decimal (AGENTS.md §16).
/// </summary>
public sealed class CompraDetalle : EntityBase
{
    /// <summary>Largo máximo de la descripción histórica.</summary>
    public const int MaxDescripcionLength = 300;

    public int CompraId { get; private set; }

    public int ProductoId { get; private set; }

    /// <summary>Descripción congelada al momento de la compra.</summary>
    public string Descripcion { get; private set; } = string.Empty;

    /// <summary>Unidades compradas; siempre mayor que cero.</summary>
    public int Cantidad { get; private set; }

    /// <summary>Costo unitario histórico; no se recalcula desde el producto.</summary>
    public decimal CostoUnitario { get; private set; }

    /// <summary>Cantidad × costo unitario, congelado al registrar la compra.</summary>
    public decimal Subtotal { get; private set; }

    public Compra? Compra { get; private set; }

    public Producto? Producto { get; private set; }

    private CompraDetalle()
    {
    }

    /// <summary>
    /// Crea un detalle validando producto, cantidad positiva y costo
    /// positivo con exactitud de dos decimales.
    /// </summary>
    public static CompraDetalle Crear(
        int productoId,
        string? descripcion,
        int cantidad,
        decimal costoUnitario)
    {
        if (productoId <= 0)
        {
            throw new ArgumentException("El producto es obligatorio.", nameof(productoId));
        }

        if (cantidad <= 0)
        {
            throw new ArgumentException(
                "La cantidad debe ser mayor que cero.", nameof(cantidad));
        }

        if (costoUnitario <= 0)
        {
            throw new ArgumentException(
                "El costo unitario debe ser mayor que cero.", nameof(costoUnitario));
        }

        if (decimal.Round(costoUnitario, 2, MidpointRounding.AwayFromZero) != costoUnitario)
        {
            throw new ArgumentException(
                "El costo unitario admite como máximo 2 decimales (AGENTS.md §16).",
                nameof(costoUnitario));
        }

        var descripcionNormalizada = string.IsNullOrWhiteSpace(descripcion)
            ? null
            : descripcion.Trim();
        if (descripcionNormalizada is null)
        {
            throw new ArgumentException(
                "La descripción del detalle es obligatoria.", nameof(descripcion));
        }

        if (descripcionNormalizada.Length > MaxDescripcionLength)
        {
            throw new ArgumentException(
                $"La descripción no puede superar {MaxDescripcionLength} caracteres.",
                nameof(descripcion));
        }

        return new CompraDetalle
        {
            ProductoId = productoId,
            Descripcion = descripcionNormalizada,
            Cantidad = cantidad,
            CostoUnitario = costoUnitario,
            Subtotal = decimal.Round(cantidad * costoUnitario, 2, MidpointRounding.AwayFromZero),
        };
    }
}

/// <summary>
/// Datos de entrada para crear o reemplazar un detalle desde la capa de
/// aplicación sin acoplar Domain a los DTOs de la API.
/// </summary>
public sealed record CompraDetalleDatos(
    int ProductoId,
    string? Descripcion,
    int Cantidad,
    decimal CostoUnitario);
