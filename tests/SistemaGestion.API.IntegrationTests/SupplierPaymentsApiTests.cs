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
using SistemaGestion.Application.PagosProveedores.Dtos;
using SistemaGestion.Domain.Authorization;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using Xunit;

namespace SistemaGestion.API.IntegrationTests;

/// <summary>
/// Tests de API de pagos a proveedores y cuenta corriente (Fase 3):
/// permisos PROVEEDORES_PAGOS_* independientes de PAGOS_*, deuda derivada de
/// compras recibidas, sobrepagos como saldo a favor, anulación lógica con
/// motivo obligatorio y aislamiento entre proveedores (AGENTS.md §41, §55).
/// </summary>
public sealed class SupplierPaymentsApiTests
    : IClassFixture<SupplierPaymentsApiTests.Factory>
{
    private const string AdminToken = "supplier-payments-admin-token";
    private const string ViewToken = "supplier-payments-view-token";
    private const string CreateToken = "supplier-payments-create-token";
    private const string CancelToken = "supplier-payments-cancel-token";
    private const string ClientPaymentsToken = "supplier-payments-client-token";
    private const string NoPermissionToken = "supplier-payments-nopermission-token";

    private const string AdminUid = "uid-supplier-payments-admin";
    private const string ViewUid = "uid-supplier-payments-view";
    private const string CreateUid = "uid-supplier-payments-create";
    private const string CancelUid = "uid-supplier-payments-cancel";
    private const string ClientPaymentsUid = "uid-supplier-payments-client";
    private const string NoPermissionUid = "uid-supplier-payments-nopermission";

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
                permisos.EfectivosPorUid[ViewUid] = new List<string>
                {
                    Permisos.ProveedoresPagosView,
                };
                permisos.EfectivosPorUid[CreateUid] = new List<string>
                {
                    Permisos.ProveedoresPagosView, Permisos.ProveedoresPagosCreate,
                };
                permisos.EfectivosPorUid[CancelUid] = new List<string>
                {
                    Permisos.ProveedoresPagosView, Permisos.ProveedoresPagosCancel,
                };
                permisos.EfectivosPorUid[ClientPaymentsUid] = new List<string>
                {
                    Permisos.PagosView, Permisos.PagosCreate,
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
                usuarios.Seed(AdminUid, "Admin", "Pagos");
                usuarios.Seed(ViewUid, "Vista", "Pagos");
                usuarios.Seed(CreateUid, "Registra", "Pagos");
                usuarios.Seed(CancelUid, "Anula", "Pagos");
                usuarios.Seed(ClientPaymentsUid, "Cliente", "Pagos");
                usuarios.Seed(NoPermissionUid, "Sin", "Permiso");
                services.AddSingleton<IUsuarioRepository>(usuarios);

                services.AddSingleton<ICompraRepository>(new FakeCompraRepository(productos));
                services.AddSingleton<IPagoProveedorRepository>(new FakePagoProveedorRepository());
            });
        }
    }

    private readonly Factory _factory;

    private readonly HttpClient _client;

    public SupplierPaymentsApiTests(Factory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private FakeCompraRepository Compras
        => (FakeCompraRepository)_factory.Services.GetRequiredService<ICompraRepository>();

    private FakePagoProveedorRepository Pagos
        => (FakePagoProveedorRepository)_factory.Services.GetRequiredService<IPagoProveedorRepository>();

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

    private static CreatePagoProveedorDto Pago(
        int? compraId = null,
        decimal importe = 100m,
        string? claveIdempotencia = null,
        MetodoPago metodo = MetodoPago.Efectivo)
        => new(
            compraId,
            importe,
            FechaPago: null,
            metodo,
            Referencia: null,
            Notas: null,
            claveIdempotencia);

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
    public async Task Register_WithoutToken_ReturnsUnauthorized()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            Pago());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithoutPermission_ReturnsForbidden()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            ViewToken,
            Pago()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Register_ClientPaymentPermission_DoesNotAuthorizeSupplierPayments()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            ClientPaymentsToken,
            Pago()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Register_OnAccount_ReturnsCreated()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        using var body = await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            CreateToken,
            Pago(importe: 250m));

        var pago = body.RootElement;
        Assert.True(pago.GetProperty("id").GetInt32() > 0);
        Assert.Equal(250m, pago.GetProperty("importe").GetDecimal());
        Assert.Equal(proveedor.Id, pago.GetProperty("proveedorId").GetInt32());
        Assert.Equal(
            (int)EstadoPagoProveedor.Registrado,
            pago.GetProperty("estado").GetInt32());
        Assert.Equal(JsonValueKind.Null, pago.GetProperty("compraId").ValueKind);
    }

    [Fact]
    public async Task Register_ImputedToPurchase_ReturnsCreatedWithPurchaseId()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var compra = Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 500m);

        using var body = await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            CreateToken,
            Pago(compra.Id, importe: 200m));

        Assert.Equal(compra.Id, body.RootElement.GetProperty("compraId").GetInt32());
    }

    [Fact]
    public async Task Register_UnknownSupplier_ReturnsNotFound()
    {
        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            "/api/v1/proveedores/987654/pagos",
            CreateToken,
            Pago()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Register_PurchaseOfAnotherSupplier_ReturnsConflict()
    {
        var proveedorA = Proveedores.Seed($"Proveedor A {Guid.NewGuid():N}");
        var proveedorB = Proveedores.Seed($"Proveedor B {Guid.NewGuid():N}");
        var compraB = Compras.Seed(proveedorB.Id, EstadoCompra.Recibida, total: 100m);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedorA.Id}/pagos",
            CreateToken,
            Pago(compraB.Id)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Register_PurchaseCancelled_ReturnsConflict()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var compra = Compras.Seed(proveedor.Id, EstadoCompra.Cancelada, total: 100m);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            CreateToken,
            Pago(compra.Id)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task Register_NonPositiveAmount_ReturnsBadRequest(decimal importe)
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            CreateToken,
            Pago(importe: importe)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_DuplicatedIdempotencyKey_ReturnsConflict()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var clave = $"key-{Guid.NewGuid():N}";

        await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            CreateToken,
            Pago(claveIdempotencia: clave));

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            CreateToken,
            Pago(claveIdempotencia: clave)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Anular_WithoutReason_ReturnsBadRequest()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var pago = Pagos.Seed(proveedor.Id, 100m);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos/{pago.Id}/anular",
            CancelToken,
            new AnularPagoProveedorDto("   ")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(EstadoPagoProveedor.Registrado, pago.Estado);
    }

    [Fact]
    public async Task Anular_Valid_KeepsRecordWithReason()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var pago = Pagos.Seed(proveedor.Id, 100m);

        using var body = await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos/{pago.Id}/anular",
            CancelToken,
            new AnularPagoProveedorDto("Cheque rechazado"));

        Assert.Equal((int)EstadoPagoProveedor.Anulado, body.RootElement.GetProperty("estado").GetInt32());
        Assert.Equal(
            "Cheque rechazado",
            body.RootElement.GetProperty("motivoAnulacion").GetString());
        Assert.Equal(100m, body.RootElement.GetProperty("importe").GetDecimal());
    }

    [Fact]
    public async Task Anular_Twice_ReturnsConflict()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var pago = Pagos.Seed(
            proveedor.Id,
            100m,
            estado: EstadoPagoProveedor.Anulado);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos/{pago.Id}/anular",
            CancelToken,
            new AnularPagoProveedorDto("Otra vez")));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Anular_PaymentOfAnotherSupplier_ReturnsNotFound()
    {
        var proveedorA = Proveedores.Seed($"Proveedor A {Guid.NewGuid():N}");
        var proveedorB = Proveedores.Seed($"Proveedor B {Guid.NewGuid():N}");
        var pagoB = Pagos.Seed(proveedorB.Id, 100m);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedorA.Id}/pagos/{pagoB.Id}/anular",
            CancelToken,
            new AnularPagoProveedorDto("Aislamiento")));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(EstadoPagoProveedor.Registrado, pagoB.Estado);
    }

    [Fact]
    public async Task Anular_WithoutPermission_ReturnsForbidden()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var pago = Pagos.Seed(proveedor.Id, 100m);

        var response = await _client.SendAsync(Request(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos/{pago.Id}/anular",
            ViewToken,
            new AnularPagoProveedorDto("Sin permiso")));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(EstadoPagoProveedor.Registrado, pago.Estado);
    }

    [Fact]
    public async Task GetPagos_IncludesCancelledWithReason()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var registrado = Pagos.Seed(proveedor.Id, 100m);
        var anulado = Pagos.Seed(
            proveedor.Id,
            50m,
            estado: EstadoPagoProveedor.Anulado);

        using var body = await SendJson(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            ViewToken);

        var pagos = body.RootElement.EnumerateArray().ToList();
        Assert.Contains(pagos, p => p.GetProperty("id").GetInt32() == registrado.Id);
        var anuladoJson = pagos.Single(p => p.GetProperty("id").GetInt32() == anulado.Id);
        Assert.Equal((int)EstadoPagoProveedor.Anulado, anuladoJson.GetProperty("estado").GetInt32());
        Assert.Equal("Anulado en seed", anuladoJson.GetProperty("motivoAnulacion").GetString());
    }

    [Fact]
    public async Task GetPagos_UnknownSupplier_ReturnsNotFound()
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/proveedores/987654/pagos", ViewToken));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetPagos_WithoutPermission_ReturnsForbidden()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        var response = await _client.SendAsync(
            Request(HttpMethod.Get, $"/api/v1/proveedores/{proveedor.Id}/pagos", NoPermissionToken));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CuentaCorriente_DerivesDebtFromReceivedPurchasesMinusValidPayments()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        var recibida = Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 300m);
        Compras.Seed(proveedor.Id, EstadoCompra.Borrador, total: 999m);

        await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            AdminToken,
            Pago(importe: 100m));
        await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            AdminToken,
            Pago(recibida.Id, importe: 50m));

        using var body = await SendJson(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedor.Id}/cuenta-corriente",
            ViewToken);

        Assert.Equal(300m, body.RootElement.GetProperty("totalComprasRecibidas").GetDecimal());
        Assert.Equal(150m, body.RootElement.GetProperty("totalPagado").GetDecimal());
        Assert.Equal(150m, body.RootElement.GetProperty("deuda").GetDecimal());
        Assert.Equal(0m, body.RootElement.GetProperty("saldoAFavor").GetDecimal());
        Assert.Equal(proveedor.Id, body.RootElement.GetProperty("proveedorId").GetInt32());
    }

    [Fact]
    public async Task CuentaCorriente_ExcludesCancelledPaymentsFromBalance()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 200m);

        Pagos.Seed(proveedor.Id, 80m);
        Pagos.Seed(
            proveedor.Id,
            70m,
            estado: EstadoPagoProveedor.Anulado);

        using var body = await SendJson(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedor.Id}/cuenta-corriente",
            ViewToken);

        Assert.Equal(80m, body.RootElement.GetProperty("totalPagado").GetDecimal());
        Assert.Equal(120m, body.RootElement.GetProperty("deuda").GetDecimal());

        var historial = body.RootElement.GetProperty("historial").EnumerateArray().ToList();
        Assert.Contains(
            historial,
            m => m.GetProperty("tipo").GetString() == "Compra");
        Assert.Contains(
            historial,
            m => m.GetProperty("tipo").GetString() == "Pago"
                && m.GetProperty("haber").GetDecimal() == 80m);
        Assert.DoesNotContain(
            historial,
            m => m.GetProperty("tipo").GetString() == "Pago"
                && m.GetProperty("haber").GetDecimal() == 70m);
    }

    [Fact]
    public async Task CuentaCorriente_Overpayment_ExposesCreditAndZeroDebt()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");
        Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 100m);

        await SendJson(
            HttpMethod.Post,
            $"/api/v1/proveedores/{proveedor.Id}/pagos",
            AdminToken,
            Pago(importe: 150m));

        using var body = await SendJson(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedor.Id}/cuenta-corriente",
            ViewToken);

        Assert.Equal(0m, body.RootElement.GetProperty("deuda").GetDecimal());
        Assert.Equal(50m, body.RootElement.GetProperty("saldoAFavor").GetDecimal());
    }

    [Fact]
    public async Task CuentaCorriente_UnknownSupplier_ReturnsNotFound()
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Get, "/api/v1/proveedores/987654/cuenta-corriente", ViewToken));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CuentaCorriente_WithoutPermission_ReturnsForbidden()
    {
        var proveedor = Proveedores.Seed($"Proveedor {Guid.NewGuid():N}");

        var response = await _client.SendAsync(Request(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedor.Id}/cuenta-corriente",
            NoPermissionToken));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CuentaCorriente_IsIsolatedPerSupplier()
    {
        var proveedorA = Proveedores.Seed($"Proveedor A {Guid.NewGuid():N}");
        var proveedorB = Proveedores.Seed($"Proveedor B {Guid.NewGuid():N}");
        Compras.Seed(proveedorA.Id, EstadoCompra.Recibida, total: 300m);
        Compras.Seed(proveedorB.Id, EstadoCompra.Recibida, total: 50m);

        using var bodyA = await SendJson(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedorA.Id}/cuenta-corriente",
            ViewToken);
        using var bodyB = await SendJson(
            HttpMethod.Get,
            $"/api/v1/proveedores/{proveedorB.Id}/cuenta-corriente",
            ViewToken);

        Assert.Equal(300m, bodyA.RootElement.GetProperty("totalComprasRecibidas").GetDecimal());
        Assert.Equal(50m, bodyB.RootElement.GetProperty("totalComprasRecibidas").GetDecimal());
        Assert.All(
            bodyA.RootElement.GetProperty("compras").EnumerateArray(),
            c => Assert.Equal(proveedorA.Id, c.GetProperty("proveedorId").GetInt32()));
        Assert.All(
            bodyB.RootElement.GetProperty("compras").EnumerateArray(),
            c => Assert.Equal(proveedorB.Id, c.GetProperty("proveedorId").GetInt32()));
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
                CancelToken => new FirebaseAuthResult(CancelUid, "cancel@test.com", EmailVerified: true),
                ClientPaymentsToken => new FirebaseAuthResult(
                    ClientPaymentsUid, "client@test.com", EmailVerified: true),
                NoPermissionToken => new FirebaseAuthResult(
                    NoPermissionUid, "nopermission@test.com", EmailVerified: true),
                _ => null,
            };

            return Task.FromResult(result);
        }
    }
}
