using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Domain.Entities;

/// <summary>
/// Compra a proveedor (Fase 3). Pertenece a un proveedor y a un usuario
/// responsable, tiene numeración correlativa única (<c>C-000001</c>) y
/// conserva el snapshot comercial de sus detalles.
///
/// Reglas de estado (functional-spec §7A):
/// Borrador → Confirmada, Borrador → Cancelada,
/// Confirmada → Recibida y Confirmada → Cancelada.
/// Recibida y Cancelada son finales. Confirmar no mueve stock; recibir sí
/// (lo ejecuta la capa de infraestructura dentro de una transacción).
/// </summary>
public sealed class Compra : EntityBase
{
    /// <summary>Largo máximo del número correlativo (C-000001).</summary>
    public const int MaxNumeroLength = 20;

    /// <summary>Largo máximo de las observaciones.</summary>
    public const int MaxObservacionesLength = 1000;

    /// <summary>Largo máximo del motivo de cancelación.</summary>
    public const int MaxMotivoCancelacionLength = 500;

    /// <summary>Numeración correlativa única; la asigna el repositorio desde la secuencia.</summary>
    public string Numero { get; private set; } = string.Empty;

    public int ProveedorId { get; private set; }

    /// <summary>Usuario interno que registró la compra (auditoría §18).</summary>
    public int UsuarioId { get; private set; }

    /// <summary>Fecha de emisión de la compra (UTC).</summary>
    public DateTime Fecha { get; private set; }

    public EstadoCompra Estado { get; private set; } = EstadoCompra.Borrador;

    public string? Observaciones { get; private set; }

    /// <summary>Total congelado a partir de los detalles (no se recalcula desde el producto).</summary>
    public decimal Total { get; private set; }

    public DateTime FechaCreacion { get; private set; }

    public DateTime? FechaConfirmacion { get; private set; }

    public DateTime? FechaRecepcion { get; private set; }

    public DateTime? FechaCancelacion { get; private set; }

    public string? MotivoCancelacion { get; private set; }

    public Proveedor? Proveedor { get; private set; }

    public Usuario? Usuario { get; private set; }

    public List<CompraDetalle> Detalles { get; private set; } = new();

    /// <summary>Historial inmutable de transiciones de estado (AGENTS.md §18).</summary>
    public List<CompraHistorial> Historial { get; private set; } = new();

    private Compra()
    {
    }

    /// <summary>
    /// Crea una compra en estado Borrador. La numeración se asigna después
    /// con <see cref="AsignarNumero"/> para que la genere la base de datos de
    /// forma segura ante concurrencia.
    /// </summary>
    public static Compra Crear(
        int proveedorId,
        int usuarioId,
        DateTime fechaUtc,
        DateTime fechaCreacionUtc,
        string? observaciones,
        IReadOnlyList<CompraDetalleDatos>? detalles)
    {
        if (proveedorId <= 0)
        {
            throw new ArgumentException("El proveedor es obligatorio.", nameof(proveedorId));
        }

        if (usuarioId <= 0)
        {
            throw new ArgumentException("El usuario responsable es obligatorio.", nameof(usuarioId));
        }

        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha de la compra debe estar en UTC (AGENTS.md §17).", nameof(fechaUtc));
        }

        if (fechaCreacionUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha de creación debe estar en UTC (AGENTS.md §17).",
                nameof(fechaCreacionUtc));
        }

        var compra = new Compra
        {
            ProveedorId = proveedorId,
            UsuarioId = usuarioId,
            Fecha = fechaUtc,
            FechaCreacion = fechaCreacionUtc,
            Observaciones = Normalizar(observaciones, MaxObservacionesLength),
            Estado = EstadoCompra.Borrador,
        };

        compra.ReemplazarDetalles(detalles);
        return compra;
    }

    /// <summary>
    /// Actualiza un borrador: proveedor, fecha, observaciones y detalles.
    /// Sólo se permite mientras la compra siga en Borrador.
    /// </summary>
    public void ActualizarBorrador(
        int proveedorId,
        DateTime fechaUtc,
        string? observaciones,
        IReadOnlyList<CompraDetalleDatos>? detalles)
    {
        if (Estado != EstadoCompra.Borrador)
        {
            throw new InvalidOperationException(
                $"Sólo se puede editar una compra en Borrador; estado actual: {Estado}.");
        }

        if (proveedorId <= 0)
        {
            throw new ArgumentException("El proveedor es obligatorio.", nameof(proveedorId));
        }

        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha de la compra debe estar en UTC (AGENTS.md §17).", nameof(fechaUtc));
        }

        ProveedorId = proveedorId;
        Fecha = fechaUtc;
        Observaciones = Normalizar(observaciones, MaxObservacionesLength);
        ReemplazarDetalles(detalles);
    }

    /// <summary>Borrador → Confirmada. No modifica stock ni genera deuda.</summary>
    public void Confirmar(DateTime fechaUtc)
    {
        if (Estado != EstadoCompra.Borrador)
        {
            throw new InvalidOperationException(
                $"Sólo las compras en Borrador pueden confirmarse; estado actual: {Estado}.");
        }

        if (Detalles.Count == 0)
        {
            throw new InvalidOperationException("La compra no tiene detalles para confirmar.");
        }

        ValidarFechaUtc(fechaUtc);
        Estado = EstadoCompra.Confirmada;
        FechaConfirmacion = fechaUtc;
    }

    /// <summary>
    /// Confirmada → Recibida. El ingreso de stock y la persistencia de este
    /// cambio los coordina el repositorio dentro de una única transacción.
    /// </summary>
    public void Recibir(DateTime fechaUtc)
    {
        if (Estado != EstadoCompra.Confirmada)
        {
            throw new InvalidOperationException(
                $"Sólo las compras confirmadas pueden recibirse; estado actual: {Estado}.");
        }

        if (Detalles.Count == 0)
        {
            throw new InvalidOperationException("La compra no tiene detalles para recibir.");
        }

        ValidarFechaUtc(fechaUtc);
        Estado = EstadoCompra.Recibida;
        FechaRecepcion = fechaUtc;
    }

    /// <summary>
    /// Borrador/Confirmada → Cancelada. Una compra recibida no se cancela
    /// por las operaciones normales (BR: conservar el ingreso de stock).
    /// </summary>
    public void Cancelar(string? motivo, DateTime fechaUtc)
    {
        if (Estado is not (EstadoCompra.Borrador or EstadoCompra.Confirmada))
        {
            throw new InvalidOperationException(
                $"Sólo pueden cancelarse compras en Borrador o Confirmada; estado actual: {Estado}.");
        }

        ValidarFechaUtc(fechaUtc);
        Estado = EstadoCompra.Cancelada;
        FechaCancelacion = fechaUtc;
        MotivoCancelacion = Normalizar(motivo, MaxMotivoCancelacionLength);
    }

    /// <summary>
    /// Asigna el número correlativo generado por la base de datos. Sólo se
    /// permite una vez y con formato no vacío.
    /// </summary>
    public void AsignarNumero(string numero)
    {
        if (!string.IsNullOrWhiteSpace(Numero))
        {
            throw new InvalidOperationException("La compra ya tiene número asignado.");
        }

        if (string.IsNullOrWhiteSpace(numero))
        {
            throw new ArgumentException("El número de compra es obligatorio.", nameof(numero));
        }

        var normalizado = numero.Trim();
        if (normalizado.Length > MaxNumeroLength)
        {
            throw new ArgumentException(
                $"El número de compra no puede superar {MaxNumeroLength} caracteres.",
                nameof(numero));
        }

        Numero = normalizado;
    }

    /// <summary>Reemplaza los detalles y recalcula el total del snapshot.</summary>
    private void ReemplazarDetalles(IReadOnlyList<CompraDetalleDatos>? datos)
    {
        if (datos is null || datos.Count == 0)
        {
            throw new ArgumentException("La compra debe tener al menos un detalle.", nameof(datos));
        }

        var nuevos = new List<CompraDetalle>(datos.Count);
        var productos = new HashSet<int>();
        foreach (var dato in datos)
        {
            var detalle = CompraDetalle.Crear(
                dato.ProductoId, dato.Descripcion, dato.Cantidad, dato.CostoUnitario);

            if (!productos.Add(detalle.ProductoId))
            {
                throw new ArgumentException(
                    $"El producto {detalle.ProductoId} está repetido en la compra. " +
                    "Unificá las cantidades en una sola línea.");
            }

            nuevos.Add(detalle);
        }

        Detalles.Clear();
        Detalles.AddRange(nuevos);
        Total = nuevos.Sum(d => d.Subtotal);
    }

    private static void ValidarFechaUtc(DateTime fechaUtc)
    {
        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha debe estar en UTC (AGENTS.md §17).", nameof(fechaUtc));
        }
    }

    private static string? Normalizar(string? valor, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var normalizado = valor.Trim();
        return normalizado.Length > maxLength
            ? normalizado[..maxLength]
            : normalizado;
    }
}
