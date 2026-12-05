using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using Xunit;

namespace SistemaGestion.Domain.UnitTests;

/// <summary>
/// Dominio de compras (Fase 3): snapshot, transiciones válidas/inválidas y
/// numeración correlativa.
/// </summary>
public sealed class ComprasTests
{
    private static readonly DateTime FechaUtc = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static Compra Nueva(
        EstadoCompra estado = EstadoCompra.Borrador,
        IReadOnlyList<CompraDetalleDatos>? detalles = null)
    {
        var compra = Compra.Crear(
            proveedorId: 3,
            usuarioId: 7,
            FechaUtc,
            FechaUtc,
            observaciones: "Reposición",
            detalles: detalles ?? new[]
            {
                new CompraDetalleDatos(1, "Melamina 18mm", 2, 100m),
                new CompraDetalleDatos(2, "Kit bisagras", 1, 50m),
            });
        compra.AsignarNumero("C-000001");

        if (estado is EstadoCompra.Confirmada or EstadoCompra.Recibida)
        {
            compra.Confirmar(FechaUtc);
        }

        if (estado == EstadoCompra.Recibida)
        {
            compra.Recibir(FechaUtc);
        }

        if (estado == EstadoCompra.Cancelada)
        {
            compra.Cancelar("Sin stock", FechaUtc);
        }

        return compra;
    }

    [Fact]
    public void Crear_ValidData_StartsInDraft_WithSnapshotTotals()
    {
        var compra = Nueva();

        Assert.Equal(EstadoCompra.Borrador, compra.Estado);
        Assert.Equal(3, compra.ProveedorId);
        Assert.Equal(7, compra.UsuarioId);
        Assert.Equal(250m, compra.Total);
        Assert.Equal(2, compra.Detalles.Count);
        Assert.Equal(200m, compra.Detalles[0].Subtotal);
        Assert.Equal("C-000001", compra.Numero);
        Assert.Empty(compra.Historial);
    }

    [Fact]
    public void Crear_WithoutDetails_Throws()
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            3, 7, FechaUtc, FechaUtc, null, Array.Empty<CompraDetalleDatos>()));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Crear_NonPositiveQuantity_Throws(int cantidad)
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            3, 7, FechaUtc, FechaUtc, null,
            new[] { new CompraDetalleDatos(1, "Línea", cantidad, 10m) }));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Crear_NonPositiveCost_Throws(decimal costo)
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            3, 7, FechaUtc, FechaUtc, null,
            new[] { new CompraDetalleDatos(1, "Línea", 1, costo) }));

    [Fact]
    public void Crear_CostWithMoreThanTwoDecimals_Throws()
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            3, 7, FechaUtc, FechaUtc, null,
            new[] { new CompraDetalleDatos(1, "Línea", 1, 10.123m) }));

    [Fact]
    public void Crear_RepeatedProduct_Throws()
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            3, 7, FechaUtc, FechaUtc, null,
            new[]
            {
                new CompraDetalleDatos(1, "Línea 1", 1, 10m),
                new CompraDetalleDatos(1, "Línea 2", 2, 20m),
            }));

    [Fact]
    public void Crear_NonUtcDate_Throws()
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            3, 7,
            new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Local),
            FechaUtc, null,
            new[] { new CompraDetalleDatos(1, "Línea", 1, 10m) }));

    [Fact]
    public void Crear_WithoutSupplier_Throws()
        => Assert.Throws<ArgumentException>(() => Compra.Crear(
            0, 7, FechaUtc, FechaUtc, null,
            new[] { new CompraDetalleDatos(1, "Línea", 1, 10m) }));

    [Fact]
    public void Confirmar_Draft_ChangesToConfirmed()
    {
        var compra = Nueva();

        compra.Confirmar(FechaUtc);

        Assert.Equal(EstadoCompra.Confirmada, compra.Estado);
        Assert.Equal(FechaUtc, compra.FechaConfirmacion);
    }

    [Fact]
    public void Confirmar_AlreadyConfirmed_Throws()
    {
        var compra = Nueva(EstadoCompra.Confirmada);

        Assert.Throws<InvalidOperationException>(() => compra.Confirmar(FechaUtc));
    }

    [Fact]
    public void Recibir_Draft_Throws()
    {
        var compra = Nueva();

        Assert.Throws<InvalidOperationException>(() => compra.Recibir(FechaUtc));
    }

    [Fact]
    public void Recibir_Confirmed_ChangesToReceived()
    {
        var compra = Nueva(EstadoCompra.Confirmada);

        compra.Recibir(FechaUtc);

        Assert.Equal(EstadoCompra.Recibida, compra.Estado);
        Assert.Equal(FechaUtc, compra.FechaRecepcion);
    }

    [Fact]
    public void Cancelar_Draft_ChangesToCancelledWithReason()
    {
        var compra = Nueva();

        compra.Cancelar("Proveedor sin stock", FechaUtc);

        Assert.Equal(EstadoCompra.Cancelada, compra.Estado);
        Assert.Equal("Proveedor sin stock", compra.MotivoCancelacion);
        Assert.Equal(FechaUtc, compra.FechaCancelacion);
    }

    [Fact]
    public void Cancelar_Received_Throws()
    {
        var compra = Nueva(EstadoCompra.Recibida);

        Assert.Throws<InvalidOperationException>(() =>
            compra.Cancelar("Intento", FechaUtc));
    }

    [Fact]
    public void Cancelar_AlreadyCancelled_Throws()
    {
        var compra = Nueva(EstadoCompra.Cancelada);

        Assert.Throws<InvalidOperationException>(() =>
            compra.Cancelar("Otra vez", FechaUtc));
    }

    [Fact]
    public void AsignarNumero_SecondTime_Throws()
    {
        var compra = Nueva();

        Assert.Throws<InvalidOperationException>(() => compra.AsignarNumero("C-000002"));
    }

    [Fact]
    public void ActualizarBorrador_Confirmed_Throws()
    {
        var compra = Nueva(EstadoCompra.Confirmada);

        Assert.Throws<InvalidOperationException>(() => compra.ActualizarBorrador(
            3, FechaUtc, null,
            new[] { new CompraDetalleDatos(1, "Línea", 1, 10m) }));
    }

    [Fact]
    public void Historial_SameState_Throws()
        => Assert.Throws<ArgumentException>(() => CompraHistorial.Crear(
            1,
            EstadoCompra.Borrador,
            EstadoCompra.Borrador,
            FechaUtc,
            usuarioId: 1));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PagoProveedor_NonPositiveAmount_Throws(decimal importe)
        => Assert.Throws<ArgumentException>(() => PagoProveedor.Crear(
            1, null, importe, FechaUtc, MetodoPago.Efectivo, null, null, usuarioId: 1));

    [Fact]
    public void PagoProveedor_AnularWithoutReason_Throws()
    {
        var pago = PagoProveedor.Crear(
            1, null, 100m, FechaUtc, MetodoPago.Efectivo, null, null, usuarioId: 1);

        Assert.Throws<ArgumentException>(() => pago.Anular("  ", FechaUtc, usuarioId: 1));
    }

    [Fact]
    public void PagoProveedor_AnularTwice_Throws()
    {
        var pago = PagoProveedor.Crear(
            1, null, 100m, FechaUtc, MetodoPago.Efectivo, null, null, usuarioId: 1);

        pago.Anular("Error", FechaUtc, usuarioId: 1);

        Assert.Throws<InvalidOperationException>(() =>
            pago.Anular("Otra vez", FechaUtc, usuarioId: 1));
    }
}
