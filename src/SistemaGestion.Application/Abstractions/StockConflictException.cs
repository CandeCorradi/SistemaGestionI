namespace SistemaGestion.Application.Abstractions;

/// <summary>
/// Conflicto de stock detectado dentro de una transacción (BR-050/BR-053).
/// La capa Application lo traduce a un resultado Conflict sin dejar
/// cambios parciales.
/// </summary>
public sealed class StockConflictException : Exception
{
    public StockConflictException(string message)
        : base(message)
    {
    }
}
