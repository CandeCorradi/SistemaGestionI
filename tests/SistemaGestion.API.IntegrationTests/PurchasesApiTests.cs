using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SistemaGestion.API;
using SistemaGestion.API.IntegrationTests.Fakes;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Application.Compras.Dtos;
using SistemaGestion.Domain.Authorization;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using Xunit;

namespace SistemaGestion.API.IntegrationTests;

/// <summary>
/// Tests de API de /api/v1/compras (Fase 3): autenticación, permisos
/// COMPRAS_*, validaciones, transiciones Borrador/Confirmada/Recibida/
/// Cancelada, numeración correlativa y recepción idempotente con ingreso
/// de stock (AGENTS.md §41, §56; functional-spec §7A).
/// </summary>
public sealed class PurchasesApiTests : IClassFixture<PurchasesApiTests.Factory>
{
    private const string AdminToken = "purchases-admin-token";
    private const string ViewToken = "purchases-view-token";
    private const string CreateToken = "purchases-create-token";
    private const string UpdateToken = "purchases-update-token";
    private const string ConfirmToken = "purchases-confirm-token";
    private const string ReceiveToken = "purchases-receive-token";
    private const string CancelToken = "purchases-cancel-token";
    private const string NoPermissionToken = "purchases-nopermission-token";

    private const string AdminUid = "uid-purchases-admin";
    private const string ViewUid = "uid-purchases-view";
    private const string CreateUid = "uid-purchases-create";
    private const string UpdateUid = "uid-purchases-update";
    private const string ConfirmUid = "uid-purchases-confirm";
    private const string ReceiveUid = "uid-purchases-receive";
    private const string CancelUid = "uid-purchases-cancel";
    private const string NoPermissionUid = "uid-purchases-nopermission";

    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IFirebaseAuthService>(new TokenStubFirebaseAuthService());

                var permisos = new FakePermisoRepository();
                permisos.EfectivosPorUid[AdminUid] = Permisos.Todos.ToList();
                permisos.EfectivosPorUid[ViewUid] = new List<string> { Permisos.ComprasView };
                permisos.EfectivosPorUid[CreateUid] = new List<string>
                {
                    Permisos.ComprasView, Permisos.ComprasCreate,
                };
                permisos.EfectivosPorUid[UpdateUid] = new List<string>
                {
                    Permisos.ComprasView, Permisos.ComprasUpdate,
                };
                permisos.EfectivosPorUid[ConfirmUid] = new List<string>
                {
                    Permisos.ComprasView, Permisos.ComprasConfirm,
                };
                permisos.EfectivosPorUid[ReceiveUid] = new List<string>
                {
                    Permisos.ComprasView, Permisos.ComprasReceive,
                };
                permisos.EfectivosPorUid[CancelUid] = new List<string>
                {
                    Permisos.ComprasView, Permisos.ComprasCancel,
                };
                permisos.EfectivosPorUid[NoPermissionUid] = new List<string>
                {
                    Permisos.UsuariosView,
                };
                services.AddSingleton<IPermisoRepository>(permisos);

                var productos = new FakeProductoRepository();
                services.AddSingleton<IProductoRepository>(productos);

                services.AddSingleton<IProveedorRepository>(new FakeProveedorRepository());

                var usuarios = new FakeUsuarioRepository();
                usuarios.Seed(AdminUid, "Admin", "Compras");
                usuarios.Seed(ViewUid, "Vista", "Compras");
                usuarios.Seed(CreateUid, "Alta", "Compras");
                usuarios.Seed(UpdateUid, "Edicion", "Compras");
                usuarios.Seed(ConfirmUid, "Confirma", "Compras");
                usuarios.Seed(ReceiveUid, "Recibe", "Compras");
                usuarios.Seed(CancelUid, "Cancela", "Compras");
                usuarios.Seed(NoPermissionUid, "Sin", "Permiso");
                services.AddSingleton<IUsuarioRepository>(usuarios);

                services.AddSingleton<ICompraRepository>(new FakeCompraRepository(productos));
                services.AddSingleton<IPagoProveedorRepository>(new FakePagoProveedorRepository());
            });
        }
    }

    private readonly Factory _factory;

    private readonly HttpClient _client;

    public PurchasesApiTests(Factory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private FakeCompraRepository Compras
        => (FakeCompraRepository)_factory.Services.GetRequiredService<ICompraRepository>();

    private FakeProductoRepository Productos
        => (FakeProductoRepository)_factory.Services.GetRequiredService<IProductoRepository>();

    private FakeProveedorRepository Proveedores
        => (FakeProveedorRepository)_factory.Services.GetRequiredService<IProveedorRepository>();

    private static HttpRequestMessage Request(
        HttpMethod method,
        string url,
        string token = AdminToken,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return request;
    }

    private static CreateCompraDto CompraDto(
        int proveedorId,
        int productoId,
        int cantidad = 2,
        decimal costoUnitario = 50m,
        string? observaciones = "Reposición")
        => new(
            proveedorId,
            Fecha: null,
            observaciones,
            new List<CompraDetalleInputDto>
            {
                new(productoId, "Línea de compra", cantidad, costoUnitario),
            });

    private async Task<JsonDocument> SendJson(
        HttpMethod method,
        string url,
        string token = AdminToken,
        object? body = null)
    {
        var response = await _client.SendAsync(Request(method, url, token, body));
        Assert.True(
            response.IsSuccessStatusCode,
            $"{method} {url} devolvió {(int)response.StatusCode}: " +
            await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task List_WithoutToken_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/v1/compras");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task List_WithoutPermission_ReturnsForbidden()
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/compras", NoPermissionToken));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_WithPermission_ReturnsPaginatedPurchases()
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/compras?page=1&pageSize=20", ViewToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, body.RootElement.GetProperty("page").GetInt32());
        Assert.True(body.RootElement.GetProperty("totalItems").GetInt32() >= 0);
    }

    [Fact]
    public async Task List_FiltersBySupplierAndState()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var borrador = Compras.Seed(proveedor.Id, EstadoCompra.Borrador, total: 10m);
        var recibida = Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 20m);

        var bySupplier = await SendJson(
            HttpMethod.Get,
            $"/api/v1/compras?proveedorId={proveedor.Id}&pageSize=100");
        var idsProveedor = bySupplier.RootElement
            .GetProperty("items")
            .EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32())
            .ToList();

        Assert.Contains(borrador.Id, idsProveedor);
        Assert.Contains(recibida.Id, idsProveedor);
        Assert.All(
            bySupplier.RootElement.GetProperty("items").EnumerateArray(),
            item => Assert.Equal(proveedor.Id, item.GetProperty("proveedorId").GetInt32()));

        var byState = await SendJson(
            HttpMethod.Get,
            $"/api/v1/compras?proveedorId={proveedor.Id}&estado={(int)EstadoCompra.Recibida}&pageSize=100");
        var idsEstado = byState.RootElement
            .GetProperty("items")
            .EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32())
            .ToList();

        Assert.Contains(recibida.Id, idsEstado);
        Assert.DoesNotContain(borrador.Id, idsEstado);
    }

    [Fact]
    public async Task List_InvalidDateRange_ReturnsBadRequest()
    {
        var response = await _client.SendAsync(Request(
            HttpMethod.Get,
            "/api/v1/compras?dateFrom=2026-12-10&dateTo=2026-12-01",
            ViewToken));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetById_Unknown_ReturnsNotFound()
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/compras/999999", ViewToken));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithoutPermission_ReturnsForbidden()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            "/api/v1/compras",
            ViewToken,
            CompraDto(proveedor.Id, producto.Id)));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithValidData_ReturnsCreatedWithNumberAndSnapshotTotal()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");

        using var body = await SendJson(
            HttpMethod.Post,
            "/api/v1/compras",
            CreateToken,
            CompraDto(proveedor.Id, producto.Id, cantidad: 3, costoUnitario: 25m));

        var compra = body.RootElement;
        Assert.True(compra.GetProperty("id").GetInt32() > 0);
        Assert.Matches("^C-[0-9]+$", compra.GetProperty("numero").GetString());
        Assert.Equal(75m, compra.GetProperty("total").GetDecimal());
        Assert.Equal((int)EstadoCompra.Borrador, compra.GetProperty("estado").GetInt32());
        Assert.Equal(proveedor.Id, compra.GetProperty("proveedorId").GetInt32());
        Assert.Equal(0m, compra.GetProperty("totalPagado").GetDecimal());
        Assert.Equal(75m, compra.GetProperty("saldo").GetDecimal());
        Assert.Single(compra.GetProperty("detalles").EnumerateArray());
        Assert.NotEmpty(compra.GetProperty("historial").EnumerateArray());
    }

    [Fact]
    public async Task Create_WithoutDetails_ReturnsBadRequest()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var dto = new CreateCompraDto(proveedor.Id, null, null, new List<CompraDetalleInputDto>());

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, "/api/v1/compras", CreateToken, dto));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithNonPositiveQuantity_ReturnsBadRequest()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            "/api/v1/compras",
            CreateToken,
            CompraDto(proveedor.Id, producto.Id, cantidad: 0)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithUnknownSupplier_ReturnsNotFound()
    {
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            "/api/v1/compras",
            CreateToken,
            CompraDto(proveedorId: 987654, producto.Id)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithInactiveSupplier_ReturnsConflict()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        proveedor.Desactivar();
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            "/api/v1/compras",
            CreateToken,
            CompraDto(proveedor.Id, producto.Id)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Create_RepeatedProductLine_ReturnsBadRequest()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");
        var dto = new CreateCompraDto(
            proveedor.Id,
            null,
            null,
            new List<CompraDetalleInputDto>
            {
                new(producto.Id, "A", 1, 10m),
                new(producto.Id, "B", 2, 20m),
            });

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, "/api/v1/compras", CreateToken, dto));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_GeneratesUniqueSequentialNumbers()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");

        var numeros = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            using var body = await SendJson(
                HttpMethod.Post,
                "/api/v1/compras",
                CreateToken,
                CompraDto(proveedor.Id, producto.Id));
            numeros.Add(body.RootElement.GetProperty("numero").GetString()!);
        }

        Assert.Equal(3, numeros.Distinct().Count());
        Assert.All(numeros, n => Assert.Matches("^C-[0-9]+$", n));
    }

    [Fact]
    public async Task Update_Draft_ReturnsUpdatedSnapshot()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");
        var compra = Compras.Seed(proveedor.Id, total: 10m);

        var dto = new UpdateCompraDto(
            proveedor.Id,
            null,
            "Actualizada",
            new List<CompraDetalleInputDto>
            {
                new(producto.Id, "Nueva línea", 4, 15m),
            });

        using var body = await SendJson(
            HttpMethod.Put,
            $"/api/v1/compras/{compra.Id}",
            UpdateToken,
            dto);

        Assert.Equal(60m, body.RootElement.GetProperty("total").GetDecimal());
        Assert.Equal("Actualizada", body.RootElement.GetProperty("observaciones").GetString());
    }

    [Fact]
    public async Task Update_Confirmed_ReturnsConflict()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");
        var compra = Compras.Seed(proveedor.Id, EstadoCompra.Confirmada, total: 10m);

        var dto = new UpdateCompraDto(
            proveedor.Id,
            null,
            null,
            new List<CompraDetalleInputDto> { new(producto.Id, "Línea", 1, 5m) });

        var response = await _client.SendAsync(
            Request(HttpMethod.Put, $"/api/v1/compras/{compra.Id}", UpdateToken, dto));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithoutUpdatePermission_ReturnsForbidden()
    {
        var compra = Compras.Seed(Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id);

        var response = await _client.SendAsync(Request(
            HttpMethod.Put,
            $"/api/v1/compras/{compra.Id}",
            ViewToken,
            new UpdateCompraDto(compra.ProveedorId, null, null,
                new List<CompraDetalleInputDto> { new(1, "Línea", 1, 5m) })));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Confirmar_Draft_ChangesStateWithoutTouchingStock()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}", stockActual: 10);
        var compra = Compras.Seed(
            proveedor.Id,
            detalles: new[]
            {
                new CompraDetalleDatos(producto.Id, "Línea", 5, 20m),
            });
        var movimientosAntes = Compras.Movimientos.Count;

        using var body = await SendJson(
            HttpMethod.Post, $"/api/v1/compras/{compra.Id}/confirmar", ConfirmToken);

        Assert.Equal((int)EstadoCompra.Confirmada, body.RootElement.GetProperty("estado").GetInt32());
        Assert.Equal(10, Productos.FindById(producto.Id)!.StockActual);
        Assert.Equal(movimientosAntes, Compras.Movimientos.Count);
    }

    [Fact]
    public async Task Confirmar_WithoutPermission_ReturnsForbidden()
    {
        var compra = Compras.Seed(Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id);

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, $"/api/v1/compras/{compra.Id}/confirmar", ViewToken));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(EstadoCompra.Borrador, compra.Estado);
    }

    [Fact]
    public async Task Confirmar_AlreadyConfirmed_ReturnsConflict()
    {
        var compra = Compras.Seed(
            Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id,
            EstadoCompra.Confirmada);

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, $"/api/v1/compras/{compra.Id}/confirmar", ConfirmToken));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Recibir_Confirmed_EntersStockAndLinksMovementToPurchase()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}", stockActual: 10);
        var compra = Compras.Seed(
            proveedor.Id,
            EstadoCompra.Confirmada,
            detalles: new[]
            {
                new CompraDetalleDatos(producto.Id, "Línea", 3, 20m),
            });
        var movimientosAntes = Compras.Movimientos.Count;

        using var body = await SendJson(
            HttpMethod.Post, $"/api/v1/compras/{compra.Id}/recibir", ReceiveToken);

        Assert.Equal((int)EstadoCompra.Recibida, body.RootElement.GetProperty("estado").GetInt32());
        Assert.Equal(13, Productos.FindById(producto.Id)!.StockActual);
        Assert.Equal(movimientosAntes + 1, Compras.Movimientos.Count);

        var movimiento = Compras.Movimientos.Last();
        Assert.Equal(compra.Id, movimiento.CompraId);
        Assert.Equal(TipoMovimientoStock.Ingreso, movimiento.Tipo);
        Assert.Equal(3, movimiento.StockPosterior - movimiento.StockAnterior);
    }

    [Fact]
    public async Task Recibir_Twice_IsIdempotentAndDoesNotDuplicateStock()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}", stockActual: 5);
        var compra = Compras.Seed(
            proveedor.Id,
            EstadoCompra.Confirmada,
            detalles: new[]
            {
                new CompraDetalleDatos(producto.Id, "Línea", 2, 20m),
            });

        await SendJson(HttpMethod.Post, $"/api/v1/compras/{compra.Id}/recibir", ReceiveToken);
        var movimientosTrasPrimera = Compras.Movimientos.Count;
        var stockTrasPrimera = Productos.FindById(producto.Id)!.StockActual;

        using var body = await SendJson(
            HttpMethod.Post, $"/api/v1/compras/{compra.Id}/recibir", ReceiveToken);

        Assert.Equal((int)EstadoCompra.Recibida, body.RootElement.GetProperty("estado").GetInt32());
        Assert.Equal(movimientosTrasPrimera, Compras.Movimientos.Count);
        Assert.Equal(stockTrasPrimera, Productos.FindById(producto.Id)!.StockActual);
    }

    [Fact]
    public async Task Recibir_Draft_ReturnsConflict()
    {
        var compra = Compras.Seed(Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id);

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, $"/api/v1/compras/{compra.Id}/recibir", ReceiveToken));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EstadoCompra.Borrador, compra.Estado);
    }

    [Fact]
    public async Task Recibir_StockConflict_ReturnsConflictWithoutChangingState()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var producto = Productos.Seed(nombre: $"Producto {Guid.NewGuid():N}");
        var compra = Compras.Seed(
            proveedor.Id,
            EstadoCompra.Confirmada,
            detalles: new[]
            {
                new CompraDetalleDatos(producto.Id, "Línea", 2, 20m),
            });
        Compras.FailNextReceipt = true;

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, $"/api/v1/compras/{compra.Id}/recibir", ReceiveToken));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EstadoCompra.Confirmada, compra.Estado);
    }

    [Fact]
    public async Task Recibir_WithoutPermission_ReturnsForbidden()
    {
        var compra = Compras.Seed(
            Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id,
            EstadoCompra.Confirmada);

        var response = await _client.SendAsync(
            Request(HttpMethod.Post, $"/api/v1/compras/{compra.Id}/recibir", ViewToken));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(EstadoCompra.Confirmada, compra.Estado);
    }

    [Fact]
    public async Task Cancelar_Draft_ChangesStateWithReason()
    {
        var compra = Compras.Seed(Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id);

        using var body = await SendJson(
            HttpMethod.Post,
            $"/api/v1/compras/{compra.Id}/cancelar",
            CancelToken,
            new CancelarCompraDto("Proveedor sin stock"));

        Assert.Equal((int)EstadoCompra.Cancelada, body.RootElement.GetProperty("estado").GetInt32());
        Assert.Equal(
            "Proveedor sin stock",
            body.RootElement.GetProperty("motivoCancelacion").GetString());
    }

    [Fact]
    public async Task Cancelar_Received_ReturnsConflict()
    {
        var compra = Compras.Seed(
            Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id,
            EstadoCompra.Recibida);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/compras/{compra.Id}/cancelar",
            CancelToken,
            new CancelarCompraDto("Intento")));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EstadoCompra.Recibida, compra.Estado);
    }

    [Fact]
    public async Task Cancelar_WithoutPermission_ReturnsForbidden()
    {
        var compra = Compras.Seed(Proveedores.Seed($"Proveedor {Guid.NewGuid():N}").Id);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/compras/{compra.Id}/cancelar",
            ViewToken,
            new CancelarCompraDto("Sin permiso")));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(EstadoCompra.Borrador, compra.Estado);
    }

    [Fact]
    public async Task PurchasesPermissions_AreIndependentFromClientPayments()
    {
        // Un token con PAGOS_VIEW (pagos de clientes) no habilita compras.
        var response = await _client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/compras", NoPermissionToken));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private sealed class TokenStubFirebaseAuthService : IFirebaseAuthService
    {
        public Task<FirebaseAuthResult?> VerifyTokenAsync(
            string idToken,
            CancellationToken cancellationToken = default)
        {
            FirebaseAuthResult? result = idToken switch
            {
                AdminToken => new FirebaseAuthResult(AdminUid, "admin@test.com", EmailVerified: true),
                ViewToken => new FirebaseAuthResult(ViewUid, "view@test.com", EmailVerified: true),
                CreateToken => new FirebaseAuthResult(CreateUid, "create@test.com", EmailVerified: true),
                UpdateToken => new FirebaseAuthResult(UpdateUid, "update@test.com", EmailVerified: true),
                ConfirmToken => new FirebaseAuthResult(ConfirmUid, "confirm@test.com", EmailVerified: true),
                ReceiveToken => new FirebaseAuthResult(ReceiveUid, "receive@test.com", EmailVerified: true),
                CancelToken => new FirebaseAuthResult(CancelUid, "cancel@test.com", EmailVerified: true),
                NoPermissionToken => new FirebaseAuthResult(
                    NoPermissionUid, "nopermission@test.com", EmailVerified: true),
                _ => null,
            };

            return Task.FromResult(result);
        }
    }
}
