using SistemaGestion.Application.Abstractions;

namespace SistemaGestion.API.IntegrationTests.Fakes;

/// <summary>
/// Publicador de notificaciones en memoria para tests de API: captura los
/// borradores sin tocar la base de datos ni el servicio real.
/// </summary>
public sealed class FakeNotificacionPublisher : INotificacionPublisher
{
    public List<NotificacionDraft> Publicados { get; } = new();

    public Task PublicarAsync(
        NotificacionDraft draft,
        CancellationToken cancellationToken = default)
    {
        Publicados.Add(draft);
        return Task.CompletedTask;
    }
}
