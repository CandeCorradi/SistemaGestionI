using SistemaGestion.Domain.Enums;

namespace SistemaGestion.Domain.Entities;

/// <summary>
/// Pago a proveedor (Fase 3). Es independiente de <see cref="Pago"/> (pagos
/// de clientes contra pedidos): no comparte tabla, permisos ni reglas.
///
/// Puede imputarse a una compra específica (<see cref="CompraId"/>) o
/// quedar a cuenta del proveedor (<see cref="CompraId"/> null). Los pagos
/// no se editan ni eliminan: se anulan lógicamente conservando el motivo
/// y la fecha de anulación (AGENTS.md §18/§57).
/// </summary>
public sealed class PagoProveedor : EntityBase
{
    public const int MaxReferenciaLength = 100;

    public const int MaxNotasLength = 500;

    public const int MaxMotivoAnulacionLength = 500;

    public const int MaxClaveIdempotenciaLength = 100;

    public int ProveedorId { get; private set; }

    /// <summary>Compra imputada; null = pago a cuenta del proveedor.</summary>
    public int? CompraId { get; private set; }

    /// <summary>Fecha del pago (UTC).</summary>
    public DateTime FechaPago { get; private set; }

    /// <summary>Importe positivo con dos decimales; puede superar la deuda (saldo a favor).</summary>
    public decimal Importe { get; private set; }

    public MetodoPago Metodo { get; private set; }

    public string? Referencia { get; private set; }

    public string? Notas { get; private set; }

    /// <summary>Usuario interno que registró el pago (auditoría §18).</summary>
    public int UsuarioId { get; private set; }

    public EstadoPagoProveedor Estado { get; private set; } = EstadoPagoProveedor.Registrado;

    public string? MotivoAnulacion { get; private set; }

    public DateTime? FechaAnulacion { get; private set; }

    public int? UsuarioAnulacionId { get; private set; }

    /// <summary>
    /// Clave opcional para evitar duplicados ante reintentos del cliente.
    /// La unicidad por proveedor la garantiza un índice de la base.
    /// </summary>
    public string? ClaveIdempotencia { get; private set; }

    public Proveedor? Proveedor { get; private set; }

    public Compra? Compra { get; private set; }

    public Usuario? Usuario { get; private set; }

    /// <summary>Usuario que anuló el pago (auditoría de la baja lógica).</summary>
    public Usuario? UsuarioAnulacion { get; private set; }

    private PagoProveedor()
    {
    }

    public static PagoProveedor Crear(
        int proveedorId,
        int? compraId,
        decimal importe,
        DateTime fechaUtc,
        MetodoPago metodo,
        string? referencia,
        string? notas,
        int usuarioId,
        string? claveIdempotencia = null)
    {
        if (proveedorId <= 0)
        {
            throw new ArgumentException("El proveedor es obligatorio.", nameof(proveedorId));
        }

        if (compraId is <= 0)
        {
            throw new ArgumentException("La compra indicada no es válida.", nameof(compraId));
        }

        if (importe <= 0)
        {
            throw new ArgumentException(
                "El importe del pago debe ser mayor que cero.", nameof(importe));
        }

        if (decimal.Round(importe, 2, MidpointRounding.AwayFromZero) != importe)
        {
            throw new ArgumentException(
                "El importe admite como máximo 2 decimales (AGENTS.md §16).",
                nameof(importe));
        }

        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha del pago debe estar en UTC (AGENTS.md §17).", nameof(fechaUtc));
        }

        if (!Enum.IsDefined(metodo))
        {
            throw new ArgumentException(
                $"El método de pago '{(int)metodo}' no es válido.", nameof(metodo));
        }

        if (usuarioId <= 0)
        {
            throw new ArgumentException(
                "El usuario que registra el pago es obligatorio.", nameof(usuarioId));
        }

        return new PagoProveedor
        {
            ProveedorId = proveedorId,
            CompraId = compraId,
            Importe = importe,
            FechaPago = fechaUtc,
            Metodo = metodo,
            Referencia = Normalizar(referencia, MaxReferenciaLength),
            Notas = Normalizar(notas, MaxNotasLength),
            UsuarioId = usuarioId,
            Estado = EstadoPagoProveedor.Registrado,
            ClaveIdempotencia = Normalizar(claveIdempotencia, MaxClaveIdempotenciaLength),
        };
    }

    /// <summary>
    /// Anula el pago conservando el registro (baja lógica). El motivo es
    /// obligatorio y un pago ya anulado no puede volver a anularse.
    /// </summary>
    public void Anular(string? motivo, DateTime fechaUtc, int usuarioId)
    {
        if (Estado == EstadoPagoProveedor.Anulado)
        {
            throw new InvalidOperationException("El pago ya está anulado.");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new ArgumentException(
                "El motivo de anulación es obligatorio.", nameof(motivo));
        }

        if (fechaUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "La fecha de anulación debe estar en UTC (AGENTS.md §17).", nameof(fechaUtc));
        }

        if (usuarioId <= 0)
        {
            throw new ArgumentException("El usuario no es válido.", nameof(usuarioId));
        }

        Estado = EstadoPagoProveedor.Anulado;
        MotivoAnulacion = Normalizar(motivo, MaxMotivoAnulacionLength);
        FechaAnulacion = fechaUtc;
        UsuarioAnulacionId = usuarioId;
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
