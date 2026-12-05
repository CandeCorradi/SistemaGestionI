using SistemaGestion.Application.Compras;
using SistemaGestion.Application.Compras.Dtos;
using SistemaGestion.Application.UnitTests.Fakes;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using Xunit;

namespace SistemaGestion.Application.UnitTests;

/// <summary>
/// Reglas de compras a proveedor (Fase 3): borrador, transiciones, snapshot
/// histórico y recepción idempotente con ingreso de stock.
/// </summary>
public sealed class ComprasServiceTests
{
    private const string Uid = "uid-compras-user";

    private static ComprasServiceTestsContext Create()
    {
        var productos = new FakeProductoRepository();
        var proveedores = new FakeProveedorRepository();
        var usuarios = new FakeUsuarioRepository();
        var compras = new FakeCompraRepository(productos);
        var pagos = new FakePagoProveedorRepository();
        var clock = new TestClock();

        usuarios.Seed(Uid);

        var service = new ComprasService(
            compras, proveedores, productos, usuarios, pagos, clock);

        return new ComprasServiceTestsContext(
            service, compras, proveedores, productos, usuarios, pagos, clock);
    }

    [Fact]
    public async Task Create_WithValidData_ReturnsDraftWithSnapshotAndNumber()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(stockActual: 10);

        var result = await ctx.Service.CreateAsync(Uid, new CreateCompraDto(
            proveedor.Id,
            Fecha: new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc),
            Observaciones: "Reposición",
            Detalles: new List<CompraDetalleInputDto>
            {
                new(producto.Id, "Melamina blanca", 5, 100.50m),
            }));

        Assert.True(result.IsSuccess);
        Assert.Equal(EstadoCompra.Borrador, result.Value.Estado);
        Assert.Equal(502.50m, result.Value.Total);
        Assert.StartsWith("C-", result.Value.Numero);
        Assert.Single(result.Value.Detalles);
        Assert.Equal("Melamina blanca", result.Value.Detalles[0].Descripcion);
        Assert.Equal(10, producto.StockActual);
        Assert.Empty(ctx.Compras.Movimientos);
    }

    [Fact]
    public async Task Create_WithInactiveSupplier_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed(activo: false);
        var producto = ctx.Productos.Seed();

        var result = await ctx.Service.CreateAsync(Uid, NewCreate(proveedor.Id, producto.Id));

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
        Assert.Empty(ctx.Compras.All);
    }

    [Fact]
    public async Task Create_WithoutDetails_ReturnsValidation()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();

        var result = await ctx.Service.CreateAsync(
            Uid, new CreateCompraDto(proveedor.Id, null, null, null));

        Assert.True(result.IsFailure);
        Assert.Equal("Validation.Error", result.Error.Code);
    }

    [Fact]
    public async Task Create_WithRepeatedProduct_ReturnsValidation()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed();

        var result = await ctx.Service.CreateAsync(Uid, new CreateCompraDto(
            proveedor.Id,
            null,
            null,
            new List<CompraDetalleInputDto>
            {
                new(producto.Id, "Línea 1", 1, 10m),
                new(producto.Id, "Línea 2", 1, 20m),
            }));

        Assert.True(result.IsFailure);
        Assert.Equal("Validation.Error", result.Error.Code);
    }

    [Fact]
    public async Task Create_WithUnknownProduct_ReturnsNotFound()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();

        var result = await ctx.Service.CreateAsync(Uid, NewCreate(proveedor.Id, 999));

        Assert.True(result.IsFailure);
        Assert.Equal("NotFound.Error", result.Error.Code);
    }

    [Fact]
    public async Task Create_UsesProductNameWhenDescriptionIsBlank()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(nombre: "MDF 18mm");

        var result = await ctx.Service.CreateAsync(Uid, NewCreate(
            proveedor.Id, producto.Id, descripcion: "  "));

        Assert.True(result.IsSuccess);
        Assert.Equal("MDF 18mm", result.Value.Detalles[0].Descripcion);
    }

    [Fact]
    public async Task Update_Draft_ReplacesDetailsAndRecalculatesTotal()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id);

        var result = await ctx.Service.UpdateAsync(compra.Id, new UpdateCompraDto(
            proveedor.Id,
            compra.Fecha,
            "Actualizada",
            new List<CompraDetalleInputDto>
            {
                new(producto.Id, "Nueva línea", 3, 25m),
            }));

        Assert.True(result.IsSuccess);
        Assert.Equal(75m, result.Value.Total);
        Assert.Single(result.Value.Detalles);
        Assert.Equal("Nueva línea", result.Value.Detalles[0].Descripcion);
    }

    [Fact]
    public async Task Update_Confirmed_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Confirmada);

        var result = await ctx.Service.UpdateAsync(compra.Id, new UpdateCompraDto(
            proveedor.Id, compra.Fecha, null,
            new List<CompraDetalleInputDto> { new(producto.Id, "Línea", 1, 10m) }));

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
    }

    [Fact]
    public async Task Confirm_Draft_DoesNotMoveStock_AndAddsHistory()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(stockActual: 10);
        var compra = ctx.Compras.Seed(proveedor.Id, detalles: new[]
        {
            new CompraDetalleDatos(producto.Id, "Línea", 4, 10m),
        });

        var result = await ctx.Service.ConfirmarAsync(Uid, compra.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(EstadoCompra.Confirmada, result.Value.Estado);
        Assert.Equal(10, producto.StockActual);
        Assert.Empty(ctx.Compras.Movimientos);
        Assert.Contains(result.Value.Historial, h => h.EstadoNuevo == EstadoCompra.Confirmada);
    }

    [Fact]
    public async Task Confirm_AlreadyConfirmed_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Confirmada);

        var result = await ctx.Service.ConfirmarAsync(Uid, compra.Id);

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
    }

    [Fact]
    public async Task Receive_Confirmed_EntersStockAndLinksMovement()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(stockActual: 10);
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Confirmada, detalles: new[]
        {
            new CompraDetalleDatos(producto.Id, "Línea", 5, 10m),
        });

        var result = await ctx.Service.RecibirAsync(Uid, compra.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(EstadoCompra.Recibida, result.Value.Estado);
        Assert.Equal(15, producto.StockActual);
        var movimiento = Assert.Single(ctx.Compras.Movimientos);
        Assert.Equal(compra.Id, movimiento.CompraId);
        Assert.Equal(TipoMovimientoStock.Ingreso, movimiento.Tipo);
        Assert.Equal(5, movimiento.Cantidad);
        Assert.Contains(result.Value.Historial, h => h.EstadoNuevo == EstadoCompra.Recibida);
    }

    [Fact]
    public async Task Receive_IsIdempotent_AndDoesNotDuplicateStock()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(stockActual: 10);
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Confirmada, detalles: new[]
        {
            new CompraDetalleDatos(producto.Id, "Línea", 5, 10m),
        });

        var first = await ctx.Service.RecibirAsync(Uid, compra.Id);
        var second = await ctx.Service.RecibirAsync(Uid, compra.Id);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(15, producto.StockActual);
        Assert.Single(ctx.Compras.Movimientos);
    }

    [Fact]
    public async Task Receive_StockConflict_RollsBackWithoutChanges()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(stockActual: 10);
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Confirmada, detalles: new[]
        {
            new CompraDetalleDatos(producto.Id, "Línea", 5, 10m),
        });
        ctx.Compras.FailNextReceipt = true;

        var result = await ctx.Service.RecibirAsync(Uid, compra.Id);

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
        Assert.Equal(10, producto.StockActual);
        Assert.Empty(ctx.Compras.Movimientos);
        Assert.Equal(EstadoCompra.Confirmada, compra.Estado);
    }

    [Fact]
    public async Task Receive_Draft_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id);

        var result = await ctx.Service.RecibirAsync(Uid, compra.Id);

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
    }

    [Fact]
    public async Task Cancel_Draft_SucceedsWithoutStock()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(stockActual: 10);
        var compra = ctx.Compras.Seed(proveedor.Id, detalles: new[]
        {
            new CompraDetalleDatos(producto.Id, "Línea", 5, 10m),
        });

        var result = await ctx.Service.CancelarAsync(
            Uid, compra.Id, new CancelarCompraDto("Proveedor sin stock"));

        Assert.True(result.IsSuccess);
        Assert.Equal(EstadoCompra.Cancelada, result.Value.Estado);
        Assert.Equal("Proveedor sin stock", result.Value.MotivoCancelacion);
        Assert.Equal(10, producto.StockActual);
        Assert.Empty(ctx.Compras.Movimientos);
    }

    [Fact]
    public async Task Cancel_Received_ReturnsConflict()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var compra = ctx.Compras.Seed(proveedor.Id, EstadoCompra.Recibida);

        var result = await ctx.Service.CancelarAsync(
            Uid, compra.Id, new CancelarCompraDto("Intento inválido"));

        Assert.True(result.IsFailure);
        Assert.Equal("Conflict.Error", result.Error.Code);
    }

    [Fact]
    public async Task HistoricalSnapshot_RemainsAfterProductChanges()
    {
        var ctx = Create();
        var proveedor = ctx.Proveedores.Seed();
        var producto = ctx.Productos.Seed(nombre: "Melamina original", precio: 100m);

        var created = await ctx.Service.CreateAsync(Uid, new CreateCompraDto(
            proveedor.Id,
            null,
            null,
            new List<CompraDetalleInputDto>
            {
                new(producto.Id, "Melamina blanca 18mm", 2, 55.25m),
            }));

        producto.Actualizar(nombre: "Melamina renombrada", precio: 999m);

        var detalle = Assert.Single(ctx.Compras.All.Single().Detalles);
        Assert.Equal("Melamina blanca 18mm", detalle.Descripcion);
        Assert.Equal(55.25m, detalle.CostoUnitario);
        Assert.Equal(110.50m, created.Value.Total);
    }

    [Fact]
    public async Task List_FiltersBySupplierStatusAndSearch()
    {
        var ctx = Create();
        var uno = ctx.Proveedores.Seed("Uno");
        var dos = ctx.Proveedores.Seed("Dos");
        ctx.Compras.Seed(uno.Id, EstadoCompra.Borrador, numero: "C-000001");
        ctx.Compras.Seed(uno.Id, EstadoCompra.Recibida, numero: "C-000002");
        ctx.Compras.Seed(dos.Id, EstadoCompra.Borrador, numero: "C-000003");

        var result = await ctx.Service.GetListAsync(
            page: 1,
            pageSize: 20,
            proveedorId: uno.Id,
            estado: EstadoCompra.Recibida,
            dateFrom: null,
            dateTo: null,
            search: "C-000002");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.TotalItems);
        Assert.Equal("C-000002", result.Value.Items[0].Numero);
    }

    private static CreateCompraDto NewCreate(
        int proveedorId,
        int productoId,
        string? descripcion = "Línea")
        => new(
            proveedorId,
            null,
            null,
            new List<CompraDetalleInputDto>
            {
                new(productoId, descripcion, 2, 50m),
            });

    private sealed record ComprasServiceTestsContext(
        ComprasService Service,
        FakeCompraRepository Compras,
        FakeProveedorRepository Proveedores,
        FakeProductoRepository Productos,
        FakeUsuarioRepository Usuarios,
        FakePagoProveedorRepository Pagos,
        TestClock Clock);
}
