using SistemaGestion.Application.Abstractions;

namespace SistemaGestion.API.IntegrationTests.Fakes;

/// <summary>
/// Unidad de trabajo para tests de API con repositorios en memoria: ejecuta
/// la operación sin abrir una transacción de PostgreSQL.
/// </summary>
public sealed class FakeUnitOfWork : IUnitOfWork
{
    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
        => await operation(cancellationToken);
}
