using SistemaGestion.Application.Abstractions;
using SistemaGestion.Domain.Common;
using SistemaGestion.Domain.Entities;
using SistemaGestion.Domain.Enums;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.Application.UnitTests.Fakes;

/// <summary>Reloj determinista para los tests de compras y pagos.</summary>
public sealed class TestClock : ITimeProvider
{
    private DateTime _utcNow = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    public DateTime UtcNow => _utcNow;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}

public sealed class FakeProductoRepository : IProductoRepository
{
    private readonly List<Producto> _productos = new();

    public IReadOnlyList<Producto> All => _productos;

    public Producto Seed(
        string nombre = "Producto SA",
        string? codigoSku = null,
        decimal precio = 100m,
        int stockActual = 10,
        int stockMinimo = 0,
        TipoProducto tipo = TipoProducto.Mueble)
    {
        var producto = Producto.Crear(
            nombre,
            codigoSku ?? $"SKU-{_productos.Count + 1:D4}",
            tipo,
            precio,
            stockActual: stockActual,
            stockMinimo: stockMinimo);
        producto.Id = _productos.Count == 0 ? 1 : _productos.Max(p => p.Id) + 1;
        _productos.Add(producto);
        return producto;
    }

    public Producto? FindById(int id) => _productos.FirstOrDefault(p => p.Id == id);

    public Task<PagedResult<Producto>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        TipoProducto? tipo,
        string? categoria,
        bool? activo,
        bool? showroom,
        bool? lowStock,
        bool? isCustom,
        CancellationToken cancellationToken = default)
        => Task.FromResult(new PagedResult<Producto>
        {
            Items = _productos
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList(),
            Page = page,
            PageSize = pageSize,
            TotalItems = _productos.Count,
        });

    public Task<Producto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(FindById(id));

    public Task<bool> SkuExistsAsync(
        string codigoSku,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_productos.Any(p =>
            p.CodigoSku == codigoSku.Trim().ToUpperInvariant()
            && (excludeId is null || p.Id != excludeId)));

    public Task<Producto> AddAsync(Producto producto, CancellationToken cancellationToken = default)
    {
        producto.Id = _productos.Count == 0 ? 1 : _productos.Max(p => p.Id) + 1;
        _productos.Add(producto);
        return Task.FromResult(producto);
    }

    public Task UpdateAsync(Producto producto, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed class FakeProveedorRepository : IProveedorRepository
{
    private readonly List<Proveedor> _proveedores = new();

    public IReadOnlyList<Proveedor> All => _proveedores;

    public Proveedor Seed(string nombre = "Proveedor SA", bool activo = true)
    {
        var proveedor = Proveedor.Crear(nombre);
        proveedor.Id = _proveedores.Count == 0 ? 1 : _proveedores.Max(p => p.Id) + 1;
        if (!activo)
        {
            proveedor.Desactivar();
        }

        _proveedores.Add(proveedor);
        return proveedor;
    }

    public Task<PagedResult<Proveedor>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        bool? activo,
        CancellationToken cancellationToken = default)
        => Task.FromResult(new PagedResult<Proveedor>
        {
            Items = _proveedores.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalItems = _proveedores.Count,
        });

    public Task<Proveedor?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(_proveedores.FirstOrDefault(p => p.Id == id));

    public Task<bool> EmailExistsAsync(
        string email,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task<Proveedor> AddAsync(Proveedor proveedor, CancellationToken cancellationToken = default)
    {
        proveedor.Id = _proveedores.Count == 0 ? 1 : _proveedores.Max(p => p.Id) + 1;
        _proveedores.Add(proveedor);
        return Task.FromResult(proveedor);
    }

    public Task UpdateAsync(Proveedor proveedor, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed class FakeUsuarioRepository : IUsuarioRepository
{
    public Dictionary<string, Usuario> PorUid { get; } = new();

    public Usuario Seed(
        string firebaseUid = "uid-test",
        string nombre = "Juan",
        string apellido = "Pérez")
    {
        var usuario = Usuario.Crear(
            $"{firebaseUid}@test.local", nombre, apellido, rolId: 1, firebaseUid);
        usuario.Id = PorUid.Count + 1;
        PorUid[firebaseUid] = usuario;
        return usuario;
    }

    public Task<Usuario?> GetByFirebaseUidAsync(
        string firebaseUid,
        CancellationToken cancellationToken = default)
        => Task.FromResult(PorUid.GetValueOrDefault(firebaseUid));

    public Task<PagedResult<Usuario>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        bool? activo = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(new PagedResult<Usuario>());

    public Task<Usuario?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(PorUid.Values.FirstOrDefault(u => u.Id == id));

    public Task<Usuario?> GetByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
        => Task.FromResult(PorUid.Values.FirstOrDefault(u => u.Email == email));

    public Task<bool> EmailExistsAsync(
        string email,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(PorUid.Values.Any(u =>
            u.Email == email && (excludeId is null || u.Id != excludeId)));

    public Task<Usuario> AddAsync(Usuario usuario, CancellationToken cancellationToken = default)
    {
        usuario.Id = PorUid.Count + 1;
        PorUid[usuario.FirebaseUid ?? string.Empty] = usuario;
        return Task.FromResult(usuario);
    }

    public Task UpdateAsync(Usuario usuario, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<int>> GetActiveStaffUserIdsAsync(
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<int>>(PorUid.Values.Select(u => u.Id).ToList());
}

/// <summary>
/// Repositorio en memoria de compras. La recepción replica el contrato:
/// aplica stock una sola vez, registra movimientos vinculados a la compra
/// y permite forzar un conflicto para probar el rollback lógico.
/// </summary>
public sealed class FakeCompraRepository : ICompraRepository
{
    private readonly FakeProductoRepository _productos;

    private readonly List<Compra> _compras = new();

    private readonly List<MovimientoStock> _movimientos = new();

    private int _nextId = 1;

    public FakeCompraRepository(FakeProductoRepository productos)
    {
        _productos = productos;
    }

    public IReadOnlyList<Compra> All => _compras;

    public IReadOnlyList<MovimientoStock> Movimientos => _movimientos;

    public bool FailNextReceipt { get; set; }

    public Compra Seed(
        int proveedorId,
        EstadoCompra estado = EstadoCompra.Borrador,
        decimal total = 100m,
        string? numero = null,
        DateTime? fecha = null,
        int usuarioId = 1,
        IReadOnlyList<CompraDetalleDatos>? detalles = null)
    {
        var fechaUtc = fecha ?? new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
        var compra = Compra.Crear(
            proveedorId,
            usuarioId,
            fechaUtc,
            fechaUtc,
            observaciones: null,
            detalles ?? new[]
            {
                new CompraDetalleDatos(1, "Detalle de prueba", 1, total),
            });

        compra.AsignarNumero(numero ?? $"C-{_nextId:D6}");

        if (estado is EstadoCompra.Confirmada or EstadoCompra.Recibida)
        {
            compra.Confirmar(fechaUtc);
        }

        if (estado == EstadoCompra.Recibida)
        {
            compra.Recibir(fechaUtc);
        }

        if (estado == EstadoCompra.Cancelada)
        {
            compra.Cancelar("Cancelada en seed", fechaUtc);
        }

        compra.Id = _nextId++;
        compra.Historial.Add(CompraHistorial.Crear(
            compra.Id, null, EstadoCompra.Borrador, fechaUtc, usuarioId, "Compra creada."));
        _compras.Add(compra);
        return compra;
    }

    public Task<PagedResult<Compra>> GetPagedAsync(
        int page,
        int pageSize,
        int? proveedorId,
        EstadoCompra? estado,
        DateTime? dateFrom,
        DateTime? dateTo,
        string? search,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<Compra> query = _compras;

        if (proveedorId.HasValue)
        {
            query = query.Where(c => c.ProveedorId == proveedorId.Value);
        }

        if (estado.HasValue)
        {
            query = query.Where(c => c.Estado == estado.Value);
        }

        var list = query.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id).ToList();

        return Task.FromResult(new PagedResult<Compra>
        {
            Items = list.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalItems = list.Count,
        });
    }

    public Task<Compra?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(_compras.FirstOrDefault(c => c.Id == id));

    public Task<Compra?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_compras.FirstOrDefault(c => c.Id == id));

    public Task<Compra> AddAsync(Compra compra, CancellationToken cancellationToken = default)
    {
        compra.Id = _nextId++;
        if (string.IsNullOrWhiteSpace(compra.Numero))
        {
            compra.AsignarNumero($"C-{compra.Id:D6}");
        }

        compra.Historial.Add(CompraHistorial.Crear(
            compra.Id,
            null,
            EstadoCompra.Borrador,
            compra.FechaCreacion,
            compra.UsuarioId,
            "Compra creada."));
        _compras.Add(compra);
        return Task.FromResult(compra);
    }

    public Task UpdateAsync(Compra compra, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<RecepcionCompraResultado> RecibirAsync(
        int compraId,
        int usuarioId,
        DateTime fechaUtc,
        CancellationToken cancellationToken = default)
    {
        var compra = _compras.FirstOrDefault(c => c.Id == compraId);
        if (compra is null)
        {
            return Task.FromResult(RecepcionCompraResultado.NoEncontrada);
        }

        if (compra.Estado == EstadoCompra.Recibida)
        {
            return Task.FromResult(RecepcionCompraResultado.YaRecibida);
        }

        if (compra.Estado != EstadoCompra.Confirmada)
        {
            return Task.FromResult(RecepcionCompraResultado.EstadoInvalido);
        }

        if (FailNextReceipt)
        {
            FailNextReceipt = false;
            return Task.FromResult(RecepcionCompraResultado.ConflictoStock);
        }

        // Simula la transacción: primero valida todo y recién después aplica.
        foreach (var detalle in compra.Detalles)
        {
            var producto = _productos.FindById(detalle.ProductoId);
            if (producto is null || !producto.Activo)
            {
                return Task.FromResult(RecepcionCompraResultado.ConflictoStock);
            }
        }

        foreach (var detalle in compra.Detalles)
        {
            var producto = _productos.FindById(detalle.ProductoId)!;
            var movimiento = MovimientoStock.Crear(
                detalle.ProductoId,
                TipoMovimientoStock.Ingreso,
                detalle.Cantidad,
                producto.StockActual,
                usuarioId,
                fechaUtc,
                motivo: $"Recepción de compra {compra.Numero}",
                referencia: compra.Numero,
                compraId: compra.Id);
            producto.FijarStock(movimiento.StockPosterior);
            movimiento.Id = _movimientos.Count == 0 ? 1 : _movimientos.Max(m => m.Id) + 1;
            _movimientos.Add(movimiento);
        }

        compra.Recibir(fechaUtc);
        compra.Historial.Add(CompraHistorial.Crear(
            compra.Id,
            EstadoCompra.Confirmada,
            EstadoCompra.Recibida,
            fechaUtc,
            usuarioId,
            "Mercadería recibida; stock ingresado."));

        return Task.FromResult(RecepcionCompraResultado.Recibida);
    }

    public Task<IReadOnlyList<Compra>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Compra>>(
            _compras.Where(c => c.ProveedorId == proveedorId)
                .OrderByDescending(c => c.Fecha)
                .ThenByDescending(c => c.Id)
                .ToList());

    public Task<decimal> GetTotalRecibidoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_compras
            .Where(c => c.ProveedorId == proveedorId && c.Estado == EstadoCompra.Recibida)
            .Sum(c => c.Total));
}

public sealed class FakePagoProveedorRepository : IPagoProveedorRepository
{
    private readonly List<PagoProveedor> _pagos = new();

    private int _nextId = 1;

    public IReadOnlyList<PagoProveedor> All => _pagos;

    public PagoProveedor Seed(
        int proveedorId,
        decimal importe,
        int? compraId = null,
        DateTime? fecha = null,
        EstadoPagoProveedor estado = EstadoPagoProveedor.Registrado,
        int usuarioId = 1,
        string? clave = null)
    {
        var pago = PagoProveedor.Crear(
            proveedorId,
            compraId,
            importe,
            fecha ?? new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            MetodoPago.Efectivo,
            referencia: null,
            notas: null,
            usuarioId,
            clave);
        pago.Id = _nextId++;

        if (estado == EstadoPagoProveedor.Anulado)
        {
            pago.Anular("Anulado en seed", new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc), usuarioId);
        }

        _pagos.Add(pago);
        return pago;
    }

    public Task AddAsync(PagoProveedor pago, CancellationToken cancellationToken = default)
    {
        if (pago.ClaveIdempotencia is not null
            && _pagos.Any(p => p.ProveedorId == pago.ProveedorId
                && p.ClaveIdempotencia == pago.ClaveIdempotencia))
        {
            throw new InvalidOperationException(
                "Ya existe un pago registrado con la misma clave de idempotencia.");
        }

        pago.Id = _nextId++;
        _pagos.Add(pago);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(PagoProveedor pago, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<PagoProveedor?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos.FirstOrDefault(p => p.Id == id));

    public Task<PagoProveedor?> GetByIdForUpdateAsync(
        int id,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<PagoProveedor>> GetByProveedorAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PagoProveedor>>(
            _pagos.Where(p => p.ProveedorId == proveedorId)
                .OrderByDescending(p => p.FechaPago)
                .ThenByDescending(p => p.Id)
                .ToList());

    public Task<decimal> GetTotalPagadoAsync(
        int proveedorId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos
            .Where(p => p.ProveedorId == proveedorId
                && p.Estado == EstadoPagoProveedor.Registrado)
            .Sum(p => p.Importe));

    public Task<decimal> GetTotalPagadoCompraAsync(
        int compraId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos
            .Where(p => p.CompraId == compraId
                && p.Estado == EstadoPagoProveedor.Registrado)
            .Sum(p => p.Importe));

    public Task<bool> ClaveExisteAsync(
        int proveedorId,
        string claveIdempotencia,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_pagos.Any(p => p.ProveedorId == proveedorId
            && p.ClaveIdempotencia == claveIdempotencia));
}
