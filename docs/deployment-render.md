# Deployment en Render

Guía operativa para publicar el Sistema de Gestión en **Render** con
PostgreSQL en **Supabase**. Complementa `render.yaml` (Blueprint) y
`docs/technical-architecture.md` §12.

```text
Navegador
    │  HTTPS
    ├──────────────► sistema-gestion-web.onrender.com   (Next.js, Docker)
    │                        │ fetch + Firebase ID Token
    │                        ▼
    └──────────────► sistema-gestion-api.onrender.com   (ASP.NET Core, Docker)
                             │ Npgsql (SSL)
                             ▼
                     Supabase PostgreSQL
                             │
              Firebase Authentication (identidad)
              Supabase Storage (imágenes)
```

- La API y el frontend son **Web Services Docker** independientes del plan
  free. El dominio `*.onrender.com` y el HTTPS los provee Render.
- La base de datos **no** vive en Render: se usa el proyecto de Supabase.
- No hay `preDeployCommand` en el plan free: las migraciones se aplican al
  arrancar la API con `Database__MigrateOnStartup=true`.

---

## 1. Requisitos previos

- Repositorio en GitHub con este código (incluidos `render.yaml` y los
  `Dockerfile`).
- Cuenta de Render conectada a GitHub.
- Proyecto de Supabase creado.
- Proyecto de Firebase con Authentication habilitado.

> Los nombres de servicio de Render son **únicos a nivel global**. Si
> `sistema-gestion-api` ya está tomado, elegí otro nombre: las URLs cambian
> y hay que reflejarlas en CORS y en `NEXT_PUBLIC_API_URL`.

---

## 2. Supabase (PostgreSQL + Storage)

### 2.1 Base de datos

1. Crear el proyecto. Elegir una región cercana a la de Render
   (`virginia` en el Blueprint) para reducir latencia.
2. **Project Settings → Database → Connection string → Session pooler**.
   Es la cadena IPv4 recomendada para servicios en la nube (la conexión
   directa de Supabase es IPv6).
3. Copiar la cadena y completar la contraseña. Debe quedar con esta forma:

```text
Host=aws-0-us-east-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<password>;SSL Mode=Require
```

Se carga en Render como `ConnectionStrings__DefaultConnection`.

> Usar el **Session pooler** (puerto 5432). El Transaction pooler (6543) no
> es adecuado para migraciones de EF Core.

### 2.2 Storage

1. Crear un bucket llamado `productos` en el proyecto definitivo
   (`qwhjpddlvfyzhmzpiwbm`).
2. Marcarlo como **público**: la API expone las imágenes con
   `/storage/v1/object/public/...` y no firma URLs. Configurar en el
   bucket **File size limit = 5 MB** y MIME permitidos
   `image/jpeg,image/png,image/webp,image/gif` (el backend valida lo
   mismo).
3. Project Settings → **API Keys** → pestaña **Publishable and secret API
   keys** → copiar la **secret key** (`sb_secret_...`).
4. Cargar en Render `SUPABASE_URL`, `SUPABASE_STORAGE_BUCKET=productos` y
   `SUPABASE_SERVICE_ROLE_KEY` (la secret key). La URL y la key deben ser
   **del mismo proyecto**: una key de otro proyecto se rechaza con
   401/400 (`Invalid Compact JWS` o `headers must have required property
   'authorization'`).

   `SUPABASE_URL` debe ser la **URL raíz del proyecto**
   (`https://<ref>.supabase.co`), **sin** `/rest/v1` ni `/storage/v1`. La
   API compone las rutas de Storage sobre esa base; con un sufijo de API
   las URLs públicas quedan mal formadas y las imágenes responden 401. La
   API valida la configuración al arrancar y registra
   `STORAGE_CONFIG_INVALID` con el motivo si detecta ese caso (falla rápido
   en lugar de publicar URLs rotas). Si ya estaba cargada con `/rest/v1`,
   corregir el valor y guardar para forzar el redeploy.
5. Guardar en Render para forzar el redeploy: la API lee estas variables
   una sola vez al arrancar.

> Las claves nuevas `sb_secret_...` **no son JWT**. La API las envía sólo
> en el header `apikey`; si se mandan también en `Authorization: Bearer`,
> Supabase intenta parsearlas como JWT y falla. La `service_role` legacy
> sí es JWT y viaja en ambos headers (la implementación lo detecta sola).
> No usar la publishable/anon key en el backend.

#### Migración de imágenes existentes

Si las imágenes están en un proyecto Supabase anterior, usar
`scripts/copy-supabase-images.ps1`. Conserva el bucket y las rutas, no
sobrescribe sin `-Force`, verifica SHA-256 y la URL pública, y no toca
PostgreSQL:

```powershell
$env:SUPABASE_SOURCE_URL = 'https://<proyecto-anterior>.supabase.co'
$env:SUPABASE_SOURCE_KEY = '<secret del proyecto anterior>'
$env:SUPABASE_TARGET_URL = 'https://qwhjpddlvfyzhmzpiwbm.supabase.co'
$env:SUPABASE_TARGET_KEY = '<secret del proyecto nuevo>'

# Verificación sin escribir
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/copy-supabase-images.ps1 -DryRun

# Copia real
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/copy-supabase-images.ps1

Remove-Item Env:SUPABASE_SOURCE_KEY, Env:SUPABASE_TARGET_KEY
```

Las rutas por defecto son las tres de `productos/1/`. Si el destino ya
tiene un objeto distinto en la misma ruta, el script falla (salvo
`-Force`). Al terminar, comprobar que las URLs públicas devuelven 200.

---

## 3. Firebase

### 3.1 Credenciales del backend (Firebase Admin)

La vía más simple y sin problemas de saltos de línea es el **JSON completo
del service account** en una sola línea:

1. Firebase Console → Project Settings → Service accounts → Generate new
   private key. Se descarga un `.json`.
2. Minificarlo a una línea (por ejemplo con `jq -c . service-account.json`).
3. Cargarlo como `Firebase__ServiceAccountJson`.

Alternativa (tres variables): `Firebase__ProjectId`,
`Firebase__ClientEmail` y `Firebase__PrivateKey`. En este caso la clave
privada debe conservar los saltos de línea reales; si se pega con `\n`
literales, `RSA.ImportFromPem` falla y Firebase queda deshabilitado.

`Firebase__StorageBucket` solo es necesario si se usan archivos privados de
Firebase; las imágenes del catálogo van a Supabase Storage.

### 3.2 Configuración pública del frontend

Firebase Console → Project Settings → General → Your apps → Web app. Copiar
`apiKey`, `authDomain`, `projectId`, `storageBucket`, `messagingSenderId` y
`appId` a las variables `NEXT_PUBLIC_FIREBASE_*`. No son secretos: viajan
al navegador.

### 3.3 Dominios autorizados y proveedores

1. Authentication → Settings → **Authorized domains** → agregar el host del
   frontend, por ejemplo `sistema-gestion-web.onrender.com` (sin `https://`).
   Sin esto, Google/email falla con `auth/unauthorized-domain`.
2. Authentication → Sign-in method → habilitar **Email/Password** y
   **Google** según lo que se vaya a usar.
3. Si se usa Google, configurar el consentimiento y el client ID en Firebase.

---

## 4. Render

### 4.1 Crear los servicios con el Blueprint

1. Render Dashboard → **New → Blueprint** → seleccionar el repositorio.
2. Render lee `render.yaml` y crea:
   - `sistema-gestion-api` (Docker, contexto raíz).
   - `sistema-gestion-web` (Docker, contexto `./frontend`).
3. Completar las variables marcadas con `sync: false` (ver §5). Render las
   pide en el asistente y no las guarda en Git.

### 4.2 Orden de carga recomendado

1. **API**: conexión de Supabase, credenciales de Firebase, Supabase
   Storage y `Database__MigrateOnStartup=true`. Desplegar.
2. Esperar a que `/health` responda 200 y las migraciones terminen.
3. **Frontend**: `NEXT_PUBLIC_API_URL` con la URL real de la API y la
   configuración pública de Firebase. Desplegar.
4. Volver a la **API** y cargar `Cors__AllowedOrigins__0` con la URL real
   del frontend (`https://…onrender.com`, sin barra final). Guardar: Render
   redepliega.

> Las `NEXT_PUBLIC_*` se inlinean en el build. Si cambia
> `NEXT_PUBLIC_API_URL`, hay que reconstruir la imagen: **Manual Deploy →
> Clear build cache & deploy**.

---

## 5. Variables de entorno

### API (`sistema-gestion-api`)

| Clave | Obligatoria | Origen |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | Sí | `Production` |
| `ConnectionStrings__DefaultConnection` | Sí | Supabase, Session pooler |
| `Database__MigrateOnStartup` | Sí | `true` |
| `Firebase__ServiceAccountJson` | Sí* | JSON del service account en una línea |
| `Firebase__ProjectId` | Sí* | Alternativa a la anterior |
| `Firebase__ClientEmail` | Sí* | Alternativa a la anterior |
| `Firebase__PrivateKey` | Sí* | Alternativa a la anterior |
| `Firebase__StorageBucket` | No | Bucket de Firebase |
| `SUPABASE_URL` | Sí | `https://<ref>.supabase.co` (proyecto definitivo) |
| `SUPABASE_STORAGE_BUCKET` | Sí | `productos` (público, límite 5 MB) |
| `SUPABASE_SERVICE_ROLE_KEY` | Sí | Settings → API Keys → **Secret key** (`sb_secret_...`) del mismo proyecto |
| `Cors__AllowedOrigins__0` | Sí | URL del frontend |
| `Gemini__ApiKey` | No | Google AI Studio |

\* El backend necesita `ServiceAccountJson` **o** el trío
`ProjectId` + `ClientEmail` + `PrivateKey`. La ausencia de credenciales no
impide arrancar, pero la autenticación responde 401.

### Frontend (`sistema-gestion-web`)

| Clave | Obligatoria |
| --- | --- |
| `NEXT_PUBLIC_API_URL` | Sí (`https://…api.onrender.com`) |
| `NEXT_PUBLIC_FIREBASE_API_KEY` | Sí |
| `NEXT_PUBLIC_FIREBASE_AUTH_DOMAIN` | Sí |
| `NEXT_PUBLIC_FIREBASE_PROJECT_ID` | Sí |
| `NEXT_PUBLIC_FIREBASE_STORAGE_BUCKET` | No |
| `NEXT_PUBLIC_FIREBASE_MESSAGING_SENDER_ID` | No |
| `NEXT_PUBLIC_FIREBASE_APP_ID` | No |
| `NEXT_PUBLIC_WHATSAPP_NUMBER` | No |
| `NEXT_PUBLIC_CURRENCY` | No (default `ARS`) |

Render inyecta `PORT` automáticamente. No hay que definirla.

---

## 6. Primer acceso (SuperAdmin)

Las migraciones crean **roles y permisos**, pero **no usuarios**. El
autorregistro y el ingreso con Google crean usuarios con rol `Cliente`.

Para habilitar el panel administrativo:

1. Abrir el frontend publicado e iniciar sesión una vez con la cuenta que
   será SuperAdmin (así se crea la fila en `Usuarios`).
2. En Supabase → SQL Editor:

```sql
UPDATE "Usuarios"
SET "RolId" = 1
WHERE "Email" = 'tu-correo@ejemplo.com';
```

3. Volver a iniciar sesión. El backend resuelve el rol en cada request, por
   lo que el menú administrativo queda disponible.

Alternativa: conservar los datos locales con `pg_dump`/`pg_restore` (incluye
la fila SuperAdmin con su Firebase UID). No copiar usuarios de prueba a
producción sin revisar sus roles.

---

## 7. Verificación posterior al deploy

```text
GET https://<api>.onrender.com/health
→ 200 {"postgres":"Healthy","status":"Healthy"}
```

- `503` / `Unhealthy`: revisar la cadena de Supabase (sesión pooler, SSL,
  contraseña) en los logs del servicio.
- Preflight CORS:

```http
OPTIONS /api/v1/productos HTTP/1.1
Origin: https://<web>.onrender.com
Access-Control-Request-Method: GET
→ 204 con Access-Control-Allow-Origin: https://<web>.onrender.com
```

- Login en el frontend, apertura del catálogo y una compra de prueba.
- Subida de una imagen para confirmar Supabase Storage.

---

## 8. Limitaciones del plan free

- El servicio **duerme** tras ~15 minutos sin tráfico: el primer request
  tarda 30–60 s (cold start).
- 512 MB de RAM y 0.1 CPU por servicio. Suficiente para una carpintería,
  no para cargas altas.
- Una sola instancia: no hay concurrencia horizontal.
- Supabase free **pausa** el proyecto tras una semana sin actividad. Se
  reactiva desde el dashboard.
- Los servicios free se recrean con cada deploy; no guardar archivos en el
  filesystem del contenedor.

---

## 9. Seguridad

- Cargar todos los secretos con `sync: false`; nunca en `render.yaml` ni en
  el repositorio (AGENTS.md §46/§47).
- `.env`, service accounts y claves privadas están en `.gitignore`.
- La clave de Gemini que estaba en `appsettings.json` **no se commiteó**
  (el archivo estaba sin trackear), pero conviene **rotarla** en Google AI
  Studio por haber estado en texto plano en el árbol de trabajo.
- El endpoint `POST /api/gemini/probar` ahora exige autenticación; aun así,
  no es un endpoint de negocio y conviene retirarlo cuando no se use.
- Revisar los logs de Render: no incluyen tokens ni claves, pero sí errores
  de Firebase/PostgreSQL útiles para diagnóstico.

---

## 10. Troubleshooting

| Síntoma | Causa probable | Solución |
| --- | --- | --- |
| `No open ports detected` | La app no escucha en `$PORT` | El `Dockerfile` ya usa `--urls http://+:${PORT:-8080}`; no fijar `ASPNETCORE_URLS` a mano |
| `/health` 503 | PostgreSQL inaccesible | Revisar Session pooler, `SSL Mode=Require`, contraseña y que el proyecto no esté pausado |
| API 401 en todo | Firebase Admin sin credenciales | Cargar `Firebase__ServiceAccountJson` (una línea) y revisar el log `Firebase no está configurado` |
| `auth/unauthorized-domain` | Dominio no autorizado | Agregar `*.onrender.com` en Firebase → Authorized domains |
| Error CORS en el navegador | Origen distinto o con barra final | `Cors__AllowedOrigins__0` exacto y redeploy de la API |
| El frontend llama a `localhost:7100` | `NEXT_PUBLIC_API_URL` ausente en el build | Cargar la variable y hacer *Clear build cache & deploy* |
| Imágenes 404 | Bucket privado, mal nombrado o imágenes no copiadas | Bucket `productos` público, `SUPABASE_STORAGE_BUCKET` correcto y `scripts/copy-supabase-images.ps1` ejecutado |
| Storage 400/401 (`Invalid Compact JWS`, `authorization`) | La key no pertenece al proyecto de `SUPABASE_URL`, o es publishable/anon | Cargar la **secret key** del proyecto correcto y redeploy de la API |
| Storage 404 al subir | Bucket inexistente en el proyecto de la URL | Crear `productos` en ese proyecto |
| Migraciones fallan al arrancar | Cadena con Transaction pooler | Usar Session pooler (5432) |
| El panel no muestra opciones | Usuario con rol `Cliente` | Actualizar `RolId = 1` (§6) |

---

## 11. Importación de datos demo (DRY-RUN y APPLY)

La importación desde la base local se prepara con estos archivos:

```text
scripts/import-demo-dryrun.sql   DRY-RUN aprobado (siempre ROLLBACK)
scripts/import-demo-precheck.sql Solo lectura: baseline antes del apply
scripts/import-demo-apply.sql    APPLY real (63 registros, COMMIT)
scripts/run-import-dryrun.ps1    Ejecutor del DRY-RUN
scripts/run-import-apply.ps1     Ejecutor del precheck y del APPLY
```

El DRY-RUN **siempre** termina en `ROLLBACK`: no persiste cambios y se conserva
como referencia de auditoría. El APPLY deriva de él y sólo agrega lo necesario
para persistir: guarda de confirmación, sincronización de secuencias y COMMIT.

### 11.1 Variable de conexión

La API lee `ConnectionStrings:DefaultConnection`
(`src/SistemaGestion.API/Program.cs` y
`src/SistemaGestion.Infrastructure/DependencyInjection.cs`), que en el entorno
corresponde a:

```text
ConnectionStrings__DefaultConnection
```

`LocalEnvFileLoader` traduce `DATABASE_CONNECTION_STRING` del `.env` a esa
clave **solo si la variable de entorno no existe**. El envoltorio respeta ese
mismo orden y, si no encuentra ninguna, pide la cadena de forma enmascarada.

### 11.2 Ejecución

```powershell
# Opción A (recomendada): el script pide la cadena y no la muestra
.\scripts\run-import-dryrun.ps1

# Opción B: cadena en un archivo de texto fuera del repositorio
.\scripts\run-import-dryrun.ps1 -CadenaArchivo "$env:USERPROFILE\.sg\conn.txt"

# Opción C: variable definida entre comillas simples (nunca sin comillas)
$env:ConnectionStrings__DefaultConnection = 'Host=...;Password=a&b$c'
.\scripts\run-import-dryrun.ps1
```

> No escribas la cadena como expresión suelta: `&` y `$` los interpreta
> PowerShell antes de llegar al script (`ParserError: No se permite usar el
> carácter de Y comercial`). El prompt, `-CadenaArchivo` y las comillas
> simples entregan el texto literal.

Si la contraseña contiene `;` o espacios, en la cadena Key=Value va entre
comillas: `Password='a;b c'`. Para incluir una comilla simple se duplica:
`Password='a''b'`. En formato URI, percent-encode (`&` → `%26`, `$` → `%24`,
`%` → `%25`, `;` → `%3B`, espacio → `%20`).

Reglas del envoltorio:

- Traduce la cadena de Npgsql a variables `PG*` de libpq: normaliza
  `SSL Mode` (`Require` → `require`, `VerifyCA` → `verify-ca`,
  `VerifyFull` → `verify-full`, …) y mapea `Timeout`, `Application Name`,
  `Search Path`, `Target Session Attributes` y certificados. Con `-Plan`
  muestra el mapeo sin conectarse.
- Rechaza el **Transaction pooler** (puerto 6543): el DRY-RUN usa tablas
  temporales, `SET LOCAL` y `LOCK TABLE` dentro de una transacción larga.
- Rechaza `localhost` salvo que se pase `-AllowLocal`.
- Exige que el SQL termine en `ROLLBACK;` y no contenga un `COMMIT`
  ejecutable.
- No imprime ni guarda la cadena: la entrega a `psql` mediante `PGPASSWORD` y
  la elimina al terminar. El log queda en
  `%TEMP%\import-demo-dryrun_<fecha>.log` (sin credenciales).
- Sale con código 0 solo si `psql` terminó bien y la sesión cerró en
  `ROLLBACK`.

### 11.3 Antes de ejecutar

- Usar la cadena del **Session pooler** (5432) con `SSL Mode=Require`.
- El script toma `LOCK TABLE ... IN EXCLUSIVE MODE`: bloquea escrituras
  mientras corre (`lock_timeout` 15 s; aborta si no puede tomarlas). Ejecutar
  con poco tráfico.
- La sección 8 del SQL compara el estado real con el preflight esperado
  (3 usuarios, 3 clientes, 1 presupuesto, Roles 5 / Permisos 41 /
  RolPermisos 127 / 19 migraciones). Si algo cambió, aborta sin escribir.

### 11.4 Precheck de solo lectura

Antes del APPLY se confirma que producción sigue igual que en el DRY-RUN
aprobado. `scripts/import-demo-precheck.sql` abre `BEGIN READ ONLY`, no
contiene sentencias de escritura y termina en `ROLLBACK`.

```powershell
.\scripts\run-import-apply.ps1 -Precheck -CadenaArchivo "$env:USERPROFILE\.sg\conn.txt"
```

El ejecutor agrega `SET default_transaction_read_only = on`, valida que el SQL
no contenga escrituras y falla con código 2 si aparece `PRECHECK CON
DIFERENCIAS`, `FALTAN:` (columnas requeridas) o `SIN SECUENCIA IDENTITY`.

El precheck informa:

- identidad de la conexión (base, usuario, servidor, versión; sin secretos);
- conteos actuales contra el baseline y el final esperado;
- `last_value` / `is_called` / próximo `nextval` de las 11 secuencias;
- contrato de columnas que el APPLY inserta;
- duplicados de negocio y referencias huérfanas (informativos).

### 11.5 APPLY (persistente)

Sólo se ejecuta con autorización explícita y con el precheck en OK. Hay dos
barreras independientes:

1. El ejecutor exige `-Ejecutar -Confirmar IMPORTAR-DEMO-63`.
2. El SQL exige `-v apply_confirm=IMPORTAR-DEMO-63` y valida el valor exacto
   antes de abrir la transacción. Si falta o no coincide, lanza un error real
   (`ON_ERROR_STOP` → psql termina con código 3) y no toca la base. No se usa
   `\q`, que terminaría con código 0 y daría una falsa sensación de éxito.

```powershell
.\scripts\run-import-apply.ps1 `
  -Ejecutar -Confirmar IMPORTAR-DEMO-63 `
  -CadenaArchivo "$env:USERPROFILE\.sg\conn.txt"
```

Diferencias respecto del DRY-RUN:

- `ON_ERROR_STOP` en la cabecera: cualquier guarda fallida aborta antes del
  `COMMIT` y PostgreSQL lo convierte en `ROLLBACK`.
- Se elimina el `BEGIN` redundante de la sección 16 (causa del
  `WARNING: there is already a transaction in progress`).
- La sección 26 ya no exige que las secuencias queden quietas: las **sincroniza**
  con `setval(seq, MAX(Id))` dentro de la transacción y verifica que el próximo
  `nextval` sea mayor que `MAX(Id)`. Sin esto, el primer `INSERT` de la API
  reutilizaría un Id importado.
- El cierre es `COMMIT;`. Después se ejecuta un bloque de verificación de solo
  lectura que informa `POST-COMMIT: OK` o `POST-COMMIT: DESAJUSTE`.

`setval` no es transaccional: si algo fallara después, quedarían huecos en la
numeración, nunca colisiones. El bloqueo `LOCK TABLE ... IN EXCLUSIVE MODE` se
mantiene hasta el cierre de la transacción.

Validación local: el script se ejecutó de punta a punta sobre PostgreSQL 18
con el esquema generado por las migraciones y un baseline simulado. Resultado:
`COMMIT`, 63 filas, `POST-COMMIT: OK`, `nextval` posterior mayor que `MAX(Id)`
en las 11 secuencias, y una segunda ejecución abortada (código 3) al detectar
que el baseline ya no coincidía.

Resultado esperado: 63 registros insertados.

| Tabla | Inicial | + | Final |
|---|---:|---:|---:|
| Clientes | 3 | 7 | 10 |
| Proveedores | 0 | 3 | 3 |
| Productos | 0 | 10 | 10 |
| ProductoImagenes | 0 | 3 | 3 |
| Presupuestos | 1 | 9 | 10 |
| PresupuestoDetalles | 1 | 10 | 11 |
| Pedidos | 0 | 3 | 3 |
| PedidoHistoriales | 0 | 12 | 12 |
| Pagos | 0 | 3 | 3 |
| Facturas | 0 | 1 | 1 |
| TrabajosRealizados | 0 | 2 | 2 |

Usuarios, Roles, Permisos, RolPermisos, UsuarioPermisos, Notificaciones,
MovimientosStock y `__EFMigrationsHistory` no se modifican.

### 11.6 Después del APPLY

1. Revisar el log `%TEMP%\import-demo-apply_<fecha>.log`: debe contener
   `APPLY: validaciones completas`, `COMMIT` y `POST-COMMIT: OK`.
2. Verificar lecturas en la API y el frontend (catálogo, showroom). No se
   necesitan credenciales de clientes para los endpoints públicos.
3. No repetir el script si el `POST-COMMIT` reportó desajustes: los datos ya
   fueron confirmados y requieren revisión manual.


---

# 12. Migración Fase 3 - compras y pagos a proveedores

La migración `20261203224912_AddComprasYPagosProveedores` es **aditiva**:

- crea `Compras`, `CompraDetalles`, `CompraHistoriales` y `PagosProveedor`;
- agrega la columna nullable `MovimientosStock.CompraId` y su índice único
  `(CompraId, ProductoId)`;
- crea la secuencia `CompraNumeroSeq`;
- inserta los permisos 42-50 y los asigna a SuperAdmin (1), Owner (2) y
  Admin (3), sin borrar ni sobrescribir permisos o asignaciones existentes.

No modifica ni elimina datos de las fases anteriores. La API aplica las
migraciones al arrancar sólo cuando `Database__MigrateOnStartup=true`.

## Validación local (sin producción)

Con PostgreSQL local en `localhost:5432`:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=sistema_gestion_dev;Username=postgres;Password=postgres"
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" ef database update --project src/SistemaGestion.Infrastructure --startup-project src/SistemaGestion.API
```

Comprobar:

1. `SELECT * FROM "__EFMigrationsHistory"` incluye
   `20261203224912_AddComprasYPagosProveedores`.
2. `SELECT COUNT(*) FROM "Permisos"` aumentó en 9 y
   `SELECT COUNT(*) FROM "RolPermisos"` en 27.
3. Crear un borrador y confirmarlo: el stock no cambia.
4. Recibirlo: aparece un `MovimientoStock` tipo `Ingreso` por línea con
   `CompraId`; repetir la recepción no duplica movimientos.
5. Registrar un pago imputado y otro a cuenta; anular el segundo con motivo y
   verificar que la deuda se recalcula.

## Producción (requiere autorización explícita)

No ejecutar contra Render/Supabase, ni modificar variables, sin autorización.
El procedimiento previsto es:

1. backup/verificación de Supabase;
2. revisión de la migración en un entorno staging con una copia;
3. deploy de la API con `Database__MigrateOnStartup=true` o `dotnet ef
   database update` controlado;
4. verificar `/health`, la tabla de migraciones y los permisos;
5. smoke test de compras, recepción idempotente, pago y cuenta corriente;
6. sólo después, deploy del frontend.

La importación demo de 63 registros no se re-ejecuta.
