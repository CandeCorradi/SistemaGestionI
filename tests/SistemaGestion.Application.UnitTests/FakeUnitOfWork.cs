using SistemaGestion.Application.Abstractions;

namespace SistemaGestion.Application.UnitTests;

/// <summary>
/// Unidad de trabajo de prueba: ejecuta la operación directamente, sin
/// transacción real. Los fakes en memoria ya aplican sus cambios de forma
/// atómica dentro del test.
/// </summary>
public sealed class FakeUnitOfWork : IUnitOfWork
{
    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
        => await operation(cancellationToken);
}
