namespace SistemaGestion.Application.Abstractions;

/// <summary>
/// Unidad de trabajo para operaciones que deben ser atómicas entre varios
/// repositorios (por ejemplo, confirmar un pedido y reservar stock en la
/// misma transacción; AGENTS.md §55/§56).
/// </summary>
public interface IUnitOfWork
{
    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}
