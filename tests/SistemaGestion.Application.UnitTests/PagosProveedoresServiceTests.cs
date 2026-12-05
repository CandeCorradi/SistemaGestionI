using SistemaGestion.Application.PagosProveedores;
using SistemaGestion.Application.PagosProveedores.Dtos;
using SistemaGestion.Application.UnitTests.Fakes;
using SistemaGestion.Domain.Enums;
using Xunit;

namespace SistemaGestion.Application.UnitTests;

/// <summary>
/// Reglas de pagos a proveedores y cuenta corriente (Fase 3): imputación,
/// sobrepagos, anulación lógica, aislamiento por proveedor y deuda derivada
/// únicamente de compras recibidas.
/// </summary>
public sealed class PagosProveedoresServiceTests
{
    private const string Uid = "uid-pagos-proveedor";

    private static Context Create()
    {
        var productos = new FakeProductoRepository();
        var proveedores = new FakeProveedorRepository();
        var usuarios = new FakeUsuarioRepository();
        var compras = new FakeCompraRepository(productos);
        var pagos = new FakePagoProveedorRepository();
        var clock = new TestClock();

        usuarios.Seed(Uid);

        var service = new PagosProveedoresService(
            pagos, compras, proveedores, usuarios, clock);

        return new Context(service, compras, proveedores, productos, usuarios, pagos, clock);
    }

    [Fact]
    public async Task Register_OnAccount_IsAllowed()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();

        var result = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: 150m));

        Assert.True(result.IsSuccess);
        Assert.Equal(150m, result.Value.Importe);
        Assert.Null(result.Value.CompraId);
        Assert.Equal(EstadoPagoProveedor.Registrado, result.Value.Estado);
        Assert.Single(ctx.Pagos.All);
    }

    [Fact]
    public async Task Register_ImputedToPurchaseOfSameSupplier_IsAllowed()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 500m);

        var result = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: 200m, compraId: compra.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(compra.Id, result.Value.CompraId);
        Assert.Equal(200m, await ctx.Pagos.GetTotalPagadoCompraAsync(compra.Id));
    }

    [Fact]
    public async Task Register_PurchaseFromAnotherSupplier_ReturnsConflict()
    {
        var ctx = Create();
        var uno = ctx.Proveedores.Seed("Uno");
        var dos = ctx.Proveedores.Seed("Dos");
        var compra = ctx.Compras.Seed(dos.Id, EstadoCompra.Recibida);

        var result = await ctx.Service.RegisterAsync(
            Uid, uno.Id, NewPayment(importe: 100m, compraId: compra.Id));

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
        Assert.Empty(ctx.Pagos.All);
    }

    [Fact]
    public async Task Register_CancelledPurchase_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Cancelada);

        var result = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: 100m, compraId: compra.Id));

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
        Assert.Empty(ctx.Pagos.All);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task Register_NonPositiveAmount_ReturnsValidation(decimal importe)
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();

        var result = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: importe));

        Assert.True(result.IsFailure);
        Assert.Equal("Validation.Error", result.Error.Code);
    }

    [Fact]
    public async Task Register_Overpayment_ShowsSupplierCredit()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        ctx.Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 100m);

        var registered = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: 150m));
        var account = await ctx.Service.GetCuentaCorrienteAsync(proveedor.Id);

        Assert.True(registered.IsSuccess);
        Assert.True(account.IsSuccess);
        Assert.Equal(0m, account.Value.Deuda);
        Assert.Equal(50m, account.Value.SaldoAFavor);
    }

    [Fact]
    public async Task Register_DuplicateIdempotencyKey_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();

        var first = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: 10m, clave: "retry-1"));
        var second = await ctx.Service.RegisterAsync(
            Uid, proveedor.Id, NewPayment(importe: 10m, clave: "retry-1"));

        Assert.True(first.IsSuccess);
        Assert.True(second.IsFailure);
        Assert.Equal("Conflict.Error", second.Error.Code);
        Assert.Single(ctx.Pagos.All);
    }

    [Fact]
    public async Task Cancel_WithReason_KeepsRecordAndExcludesItFromTotals()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var pago = ctx.Pagos.Seed(proveedor.Id, importe: 80m);

        var result = await ctx.Service.AnularAsync(
            Uid, proveedor.Id, pago.Id, new AnularPagoProveedorDto("Error de carga"));

        Assert.True(result.IsSuccess);
        Assert.Equal(EstadoPagoProveedor.Anulado, result.Value.Estado);
        Assert.Equal("Error de carga", result.Value.MotivoAnulacion);
        Assert.Single(ctx.Pagos.All);
        Assert.Equal(0m, await ctx.Pagos.GetTotalPagadoAsync(proveedor.Id));
        Assert.True(await ctx.Service.GetCuentaCorrienteAsync(proveedor.Id) is var account
            && account.IsSuccess
            && account.Value.TotalPagado == 0m);
    }

    [Fact]
    public async Task Cancel_WithoutReason_ReturnsValidation()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var pago = ctx.Pagos.Seed(proveedor.Id, importe: 80m);

        var result = await ctx.Service.AnularAsync(
            Uid, proveedor.Id, pago.Id, new AnularPagoProveedorDto("  "));

        Assert.True(result.IsFailure);
        Assert.Equal("Validation.Error", result.Error.Code);
        Assert.Equal(EstadoPagoProveedor.Registrado, pago.Estado);
    }

    [Fact]
    public async Task Cancel_PaymentOfAnotherSupplier_ReturnsNotFound()
    {
        var ctx = Create();
        var uno = ctx.Proveedores.Seed("Uno");
        var dos = ctx.Proveedores.Seed("Dos");
        var pago = ctx.Pagos.Seed(dos.Id, importe: 80m);

        var result = await ctx.Service.AnularAsync(
            Uid, uno.Id, pago.Id, new AnularPagoProveedorDto("Motivo"));

        Assert.True(result.IsFailure);
        Assert.Equal("NotFound.Error", result.Error.Code);
        Assert.Equal(EstadoPagoProveedor.Registrado, pago.Estado);
    }

    [Fact]
    public async Task CurrentAccount_OnlyReceivedPurchasesGenerateDebt()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        ctx.Compras.Seed(proveedor.Id, EstadoCompra.Borrador, total: 100m);
        ctx.Compras.Seed(proveedor.Id, EstadoCompra.Confirmada, total: 200m);
        ctx.Compras.Seed(proveedor.Id, EstadoCompra.Recibida, total: 300m);
        ctx.Pagos.Seed(proveedor.Id, importe: 50m);

        var result = await ctx.Service.GetCuentaCorrienteAsync(proveedor.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(300m, result.Value.TotalComprasRecibidas);
        Assert.Equal(50m, result.Value.TotalPagado);
        Assert.Equal(250m, result.Value.Deuda);
        Assert.Equal(0m, result.Value.SaldoAFavor);
        Assert.Equal(3, result.Value.Compras.Count);
        Assert.Equal(2, result.Value.Historial.Count);
        Assert.Equal(300m, result.Value.Historial[0].Debe);
        Assert.Equal(50m, result.Value.Historial[1].Haber);
        Assert.Equal(250m, result.Value.Historial[1].SaldoAcumulado);
    }

    [Fact]
    public async Task CurrentAccount_IsIsolatedPerSupplier()
    {
        var ctx = Create();
        var uno = ctx.Proveedores.Seed("Uno");
        var dos = ctx.Proveedores.Seed("Dos");
        ctx.Compras.Seed(uno.Id, EstadoCompra.Recibida, total: 100m);
        ctx.Compras.Seed(dos.Id, EstadoCompra.Recibida, total: 900m);
        ctx.Pagos.Seed(uno.Id, importe: 30m);
        ctx.Pagos.Seed(dos.Id, importe: 500m);

        var result = await ctx.Service.GetCuentaCorrienteAsync(uno.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(100m, result.Value.TotalComprasRecibidas);
        Assert.Equal(30m, result.Value.TotalPagado);
        Assert.Equal(70m, result.Value.Deuda);
        Assert.Single(result.Value.Compras);
        Assert.Single(result.Value.Pagos);
    }

    [Fact]
    public async Task CurrentAccount_IncludesCancelledPaymentsWithReason()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var pago = ctx.Pagos.Seed(proveedor.Id, importe: 80m);
        await ctx.Service.AnularAsync(
            Uid, proveedor.Id, pago.Id, new AnularPagoProveedorDto("Duplicado"));

        var result = await ctx.Service.GetCuentaCorrienteAsync(proveedor.Id);

        Assert.True(result.IsSuccess);
        var anulado = Assert.Single(result.Value.Pagos);
        Assert.Equal(EstadoPagoProveedor.Anulado, anulado.Estado);
        Assert.Equal("Duplicado", anulado.MotivoAnulacion);
        Assert.Empty(result.Value.Historial);
    }

    private static CreatePagoProveedorDto NewPayment(
        decimal importe,
        int? compraId = null,
        string? clave = null)
        => new(
            compraId,
            importe,
            new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc),
            MetodoPago.Transferencia,
            "REF-1",
            null,
            clave);

    private sealed record Context(
        PagosProveedoresService Service,
        FakeCompraRepository Compras,
        FakeProveedorRepository Proveedores,
        FakeProductoRepository Productos,
        FakeUsuarioRepository Usuarios,
        FakePagoProveedorRepository Pagos,
        TestClock Clock);
}
