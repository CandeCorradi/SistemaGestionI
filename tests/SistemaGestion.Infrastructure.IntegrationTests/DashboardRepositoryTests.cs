using Microsoft.EntityFrameworkCore;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Infrastructure.Persistence;
using SistemaGestion.Infrastructure.Persistence.Repositories;
using Xunit;

namespace SistemaGestion.Infrastructure.IntegrationTests;

/// <summary>
/// Tests de integración del dashboard contra PostgreSQL: el conteo de
/// entregas del mes debe incluir pedidos Entregado y Completado (un pedido
/// completado conserva su FechaEntrega y no debe desaparecer del indicador).
/// Comparte la colección aislada con el resto de los repositorios.
/// </summary>
[Collection("postgres-test-db")]
public sealed class DashboardRepositoryTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5432;Database=sistemagestion_test;Username=postgres;Password=1234";

    public DashboardRepositoryTests()
    {
        using var context = NewContext();
        context.Database.EnsureDeleted();
        context.Database.EnsureCreated();
    }

    [Fact]
    public async Task CountPedidosEntregados_IncludesCompletedOrders_BrDash()
    {
        using var seedContext = NewContext();
        var cliente = Cliente.Crear("Cliente", "Dashboard", "dashboard@test.com");
        await seedContext.Clientes.AddAsync(cliente);
        await seedContext.SaveChangesAsync();

        var dentroDelMes = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
        var fueraDelMes = new DateTime(2026, 11, 5, 12, 0, 0, DateTimeKind.Utc);
        var desde = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var hasta = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        await SeedPedidoEntregadoAsync(seedContext, cliente.Id, dentroDelMes, completar: false);
        await SeedPedidoEntregadoAsync(seedContext, cliente.Id, dentroDelMes, completar: true);
        await SeedPedidoEntregadoAsync(seedContext, cliente.Id, fueraDelMes, completar: true);

        using var readContext = NewContext();
        var repository = new DashboardRepository(readContext);

        var total = await repository.CountPedidosEntregadosAsync(desde, hasta);

        Assert.Equal(2, total);
    }

    private static async Task SeedPedidoEntregadoAsync(
        SistemaGestionDbContext context,
        int clienteId,
        DateTime fechaEntrega,
        bool completar)
    {
        var presupuesto = Presupuesto.Crear(
            clienteId, null, null, null, fechaEntrega.AddDays(-10));
        presupuesto.AgregarDetalle(PresupuestoDetalle.Crear(
            "Mueble", cantidad: 1, precioUnitario: 100m, descuento: 0m));
        await context.Presupuestos.AddAsync(presupuesto);
        await context.SaveChangesAsync();

        var pedido = Pedido.Crear(
            clienteId, presupuesto.Id, 100m, fechaEntrega.AddDays(-9));
        pedido.Confirmar();
        pedido.IniciarProduccion(fechaEntrega.AddDays(-5));
        pedido.MarcarListo(fechaEntrega.AddDays(-1));
        pedido.Entregar(fechaEntrega);

        if (completar)
        {
            pedido.Completar();
        }

        await context.Pedidos.AddAsync(pedido);
        await context.SaveChangesAsync();
    }

    private static SistemaGestionDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<SistemaGestionDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        return new SistemaGestionDbContext(options);
    }
}
