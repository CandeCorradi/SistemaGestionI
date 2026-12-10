# Arquitectura Técnica — Sistema de Gestión

## 1. Propósito

Define la arquitectura del sistema: monolito modular, backend en .NET 10 con separación en capas y frontend Next.js orientado por features. Es la referencia técnica oficial junto con `AGENTS.md`.

## 2. Stack

```text
Backend:  C# 14 · .NET 10 LTS · ASP.NET Core 10 · EF Core 10 · Npgsql · PostgreSQL
          Firebase Authentication (Admin SDK) · Supabase Storage · Serilog · OpenAPI
Frontend: Next.js 16 (App Router) · React · TypeScript estricto
          Bootstrap 5.3.8 · Bootstrap Icons · PWA
```

## 3. Principios

- Monolito **modular**; sin microservicios, eventos distribuidos ni infraestructura innecesaria.
- El **backend es la autoridad** en reglas de negocio y seguridad; el frontend solo mejora UX.
- Cambios incrementales pequeños y verificables; documentación y código evolucionan juntos.
- `Turnos`/`Agenda`/`Mayorista` quedan explícitamente fuera del alcance nuevo.

## 4. Arquitectura del backend

Dependencias (solo hacia abajo):

```text
SistemaGestion.Domain
        ↑
SistemaGestion.Application
        ↑
SistemaGestion.Infrastructure
        ↑
SistemaGestion.API
```

`SistemaGestion.Shared` contiene tipos transversales sin dependencias (Result, PagedResult) y es referenciado por Application y API. **Domain no depende de Infrastructure ni de Shared.**

### Capas

| Capa | Responsabilidad |
|------|-----------------|
| `Domain` | Entidades, value objects, enums, invariantes y reglas de negocio core |
| `Application` | Casos de uso, DTOs, validadores, interfaces, consultas/comandos, coordinación |
| `Infrastructure` | EF Core, PostgreSQL/Npgsql, Firebase (auth/storage), servicios externos, persistencia |
| `API` | Controllers delgados, middleware, configuración, autenticación, autorización, filtros, OpenAPI |

Reglas:

- Controllers **delgados**; sin lógica de negocio.
- Nunca exponer entidades EF: siempre DTOs.
- Cálculos comerciales deterministas en backend (`decimal`).
- Validación con FluentValidation en Application cuando corresponda; la API valida entrada antes del caso de uso.
- Errores en formato **Problem Details** (RFC 7807) vía middleware global.

## 5. Persistencia

- PostgreSQL es la única base de datos (`UseNpgsql`).
- DbContext: `SistemaGestionDbContext` en `Infrastructure/Persistence`.
- IDs principales `INTEGER`/`BIGINT` autogenerados (no UUID salvo justificación).
- Migraciones versionadas en Git; nunca editar la base de producción a mano.
- `AsNoTracking()` en consultas de solo lectura; sin lazy loading.
- Auditar operaciones críticas; registrar movimientos de stock; historial de estados de pedidos.
- Baja lógica (soft delete) solo cuando aporta valor histórico; los datos de pedidos/pagos/facturación se preservan.
- La reactivación es una actualización (`PATCH` con `activo: true`) que exige el permiso de edición del módulo, nunca el de eliminación. Los listados administrativos ofrecen filtro Activos/Inactivos/Todos.

### Compras, pagos a proveedores y cuenta corriente (Fase 3)

- `Compra` es un agregado independiente de `Pedido`: pertenece a un proveedor y a un usuario, conserva el snapshot de sus líneas (descripción y costo histórico) y su total en `decimal`.
- El número correlativo (`C-000001`) lo genera la secuencia PostgreSQL `CompraNumeroSeq`; nunca lo calcula el frontend ni un `MAX(Id)`.
- Confirmar no mueve stock. Recibir se ejecuta en `CompraRepository` dentro de una transacción serializable: bloquea la fila de la compra, crea un `MovimientoStock` de tipo `Ingreso` por línea (con `CompraId`), aplica el stock con CAS y registra el historial. Es idempotente y no deja estados parciales.
- `PagoProveedor` es independiente de `Pago` (cliente). Se imputa a una compra no cancelada del mismo proveedor o queda a cuenta; la anulación es lógica y exige motivo.
- La deuda y el saldo a favor se derivan en cada consulta (`compras Recibidas - pagos Registrados`), sin columna mutable ni tabla de movimientos de cuenta. Los sobrepagos se exponen como saldo a favor.
- Permisos independientes: `COMPRAS_*` y `PROVEEDORES_PAGOS_*` (ids 42-50). El frontend sólo oculta acciones; el backend valida cada operación.
- Endpoints: `api-spec §14A`. Migración aditiva: `AddComprasYPagosProveedores` (tablas `Compras`, `CompraDetalles`, `CompraHistoriales`, `PagosProveedor`, columna nullable `MovimientosStock.CompraId`, secuencia y permisos).

### Integración ventas–stock

- `IUnitOfWork` coordina en una única transacción de EF Core la transición del pedido, su historial y los movimientos de stock (`AGENTS.md §55/§56`).
- Al confirmar un pedido se crean movimientos `Reserva` por producto estándar (agrupando líneas repetidas) con `PedidoId`; la reserva descuenta `StockActual` con CAS.
- Al cancelar un pedido confirmado se crean movimientos `Liberacion` que devuelven el stock reservado.
- La entrega y la facturación no generan un segundo `Egreso`: la reserva ya consumió el stock.
- Los muebles a medida (`EsPersonalizado`) y las líneas libres no reservan stock de producto terminado.
- Migración aditiva: `AddPedidoStockMovements` (columna nullable `MovimientosStock.PedidoId`, FK e índice único por pedido/producto/tipo).

## 6. Autenticación y autorización

Flujo:

```text
Firebase UID → Usuario interno → Roles → Permisos → Autorización → Endpoint
```

- Firebase administra la identidad externa; el backend valida los ID Tokens con Firebase Admin SDK.
- Roles fijos: `SuperAdmin`, `Owner`, `Admin`, `Empleado`, `Cliente`.
- Permisos granulares configurables (p. ej. `CLIENTES_VIEW`, `CLIENTES_CREATE`). La autorización nunca depende solo del nombre del rol.
- El backend determina siempre la identidad real; nunca confiar en IDs/roles/permissions enviados por el frontend.
- Aislamiento de cliente: propiedad de recursos verificada en backend.

## 7. Storage

- Imágenes en **Supabase Storage** (decisión del proyecto que reemplaza a
  Firebase Storage — AGENTS.md §3.6); PostgreSQL guarda solo las tablas de
  referencias `ProductoImagenes` y `TrabajoRealizadoImagenes` (BR-101, BR-192).
- Implementación: `IStorageService` (Application) →
  `SupabaseStorageService` (Infrastructure) con la API REST del bucket,
  usando `SUPABASE_URL` / `SUPABASE_STORAGE_BUCKET` /
  `SUPABASE_SERVICE_ROLE_KEY` del `.env` (nunca versionado).
- Autenticación: la key viaja en el header `apikey`; sólo la
  `service_role` legacy (JWT) se agrega también como
  `Authorization: Bearer`. Las claves nuevas `sb_secret_...` no son JWT y
  no deben enviarse como Bearer.
- Validación de archivos: extensión, MIME, tamaño, autorización, ruta/eliminación y archivos huérfanos.
- Lectura pública mediante URLs `/storage/v1/object/public/...`;
  errores de storage → ProblemDetails `Storage.Error` (503).
- Consumidores: endpoints de imágenes de producto (api-spec §13),
  imágenes de trabajos realizados (api-spec §12C) y los recursos
  públicos catálogo (§12A) y vidriera (§12B).

## 8. API REST

- Prefijo `/api/v1`, convenciones consistentes, paginación server-side (page/pageSize+search+filtros+orden).
- Endpoints corresponden a capacidades de negocio, no a tablas de la base de datos.
- Health checks: `/health` (API + PostgreSQL + dependencias configuradas).
- OpenAPI actualizado junto al código.

## 9. Arquitectura del frontend

```text
frontend/src/
├── app/            → rutas (grupos: (public), (auth), (admin), (gestion), (cliente))
├── components/     → ui/, layout/, domain/
├── features/       → auth/, customers/, suppliers/, products/, ..., reports/
├── services/       → consumo centralizado de la API
├── hooks/
├── lib/
├── types/
├── config/
└── validators/
```

- Sin `fetch()` disperso: los módulos consumen la API mediante servicios centralizados.
- Bootstrap 5.3.8 + Bootstrap Icons como base visual; componentes reutilizables.
- PWA (implementada, roadmap Phase 21): manifest en `app/manifest.ts`,
  iconos en `public/icons/` y `public/sw.js` que cachea SÓLO assets
  inmutables de `/_next/static` (nunca `/api/` ni HTML); el service
  worker se registra en producción (`ServiceWorkerRegister`). Las
  operaciones comerciales siempre requieren conexión con la API.
- La lógica no vive toda en `app/`.

## 10. Observabilidad

- **Logging estructurado** con Serilog; nunca registrar contraseñas, ID tokens, claves ni secretos.
- Las reactivaciones registran un evento estructurado (`CLIENT_REACTIVATED`, `SUPPLIER_REACTIVATED`, `PRODUCT_REACTIVATED`, `USER_REACTIVATED`).
- **Auditoría funcional** (quién/qué/cuándo) separada del logging técnico.
- Errores globales con Problem Details sin stack traces en producción.

## 11. Testing

```text
Unit tests (xUnit)                    → Domain y Application
API integration tests                 → WebApplicationFactory
Infrastructure integration tests      → PostgreSQL aislado (Fase 4+)
E2E (Playwright)                      → flujos críticos (Fases 22-23)
```

EF InMemory puede usarse en ciertos unit tests, nunca como sustituto de PostgreSQL real.

E2E (implementado, roadmap Phases 22-23): suite Playwright en
`frontend/e2e/` (`npm run test:e2e`) con proyectos Chromium, workers
seriales y reintentos. Requiere API (`:7100`) y Next (`:3000`) activos
y los usuarios demo de `playwright.config.ts`. Flujos cubiertos:
smoke de accesos y vidriera pública, flujo comercial completo
(presupuesto → pedido → pago) y administración de trabajos realizados.

## 12. Deployment

- Entornos separados: Development, Testing, Staging, Production.
- Objetivo: Render (Web Services Docker) + PostgreSQL en Supabase.
- Blueprint `render.yaml`, Dockerfiles y guía operativa en
  `docs/deployment-render.md`.
- Las migraciones se aplican al arrancar la API con
  `Database:MigrateOnStartup` (el plan free de Render no ofrece
  `preDeployCommand`).
- CORS se configura por entorno con `Cors:AllowedOrigins`; el frontend
  llama a la API directamente.