# Backup y restore — PostgreSQL y Supabase Storage

Este documento define el procedimiento operativo para respaldar y restaurar el
Sistema de Gestión. Cubre **dos activos distintos**:

1. **PostgreSQL**: datos, esquema, migraciones, permisos y secuencias.
2. **Supabase Storage**: archivos binarios de imágenes. **No están dentro de
   PostgreSQL**; un `pg_dump` solo guarda las rutas (`Path`), no los archivos.

> Regla: un backup de base de datos sin backup de Storage deja imágenes rotas
> aunque la base se restaure correctamente.

---

## 1. Frecuencia y retención

| Activo | Frecuencia | Retención mínima |
|---|---|---|
| PostgreSQL — backup completo | Diario, 03:00 UTC | 7 diarios |
| PostgreSQL — backup semanal | Domingos | 4 semanales |
| PostgreSQL — backup mensual | Primer día del mes | 12 mensuales |
| PostgreSQL — backup manual | Antes de cada migración o deploy | Hasta validar el cambio |
| Supabase Storage | Diario o semanal, según volumen | Igual que el backup de PostgreSQL |
| Storage — backup manual | Antes de importaciones masivas | Hasta validar la importación |

Para un negocio de este tamaño, un backup diario + uno manual antes de cada
migración es suficiente. La prueba de restore debe hacerse **al menos una vez
por trimestre** y antes de un cambio de esquema importante.

---

## 2. Dónde se guardan

- **Fuera del repositorio**, en una carpeta cifrada o un servicio de archivos
  (NAS, OneDrive/SharePoint corporativo, Backblaze B2, etc.).
- Nunca en `graphify-out/`, `bin/`, `obj/`, `frontend/.next/` ni en el repo.
- El script usa por defecto:

```text
%USERPROFILE%\SistemaGestionBackups\
```

- Cada backup genera:
  - `sistema_gestion_<base>_<timestamp>.dump` (formato custom de PostgreSQL).
  - `sistema_gestion_<base>_<timestamp>.dump.sha256` (integridad).
- Restringir el acceso a esa carpeta: contiene datos de clientes, pagos y
  proveedores.

---

## 3. Backup de PostgreSQL

### 3.1 Requisitos

- `pg_dump` instalado (PostgreSQL 18 en este equipo).
- Cadena de conexión de producción en un archivo fuera del repo, por ejemplo:

```text
%USERPROFILE%\.sg\prod.txt
```

No pegues la cadena en el chat ni la escribas en el historial de PowerShell.

### 3.2 Comando

```powershell
.\scripts\backup-restore-postgres.ps1 `
  -Action Backup `
  -ConnectionStringFile "$env:USERPROFILE\.sg\prod.txt" `
  -OutputDir "$env:USERPROFILE\SistemaGestionBackups" `
  -RetentionDays 30 `
  -Schema public
```

El script:

- Lee la cadena desde el archivo o desde
  `$env:ConnectionStrings__DefaultConnection`.
- No imprime la cadena ni la contraseña.
- Ejecuta `pg_dump --format=custom --no-owner --no-privileges` sobre el
  esquema `public` (datos de la aplicación).
- Calcula SHA-256 y lo guarda al lado del `.dump`.
- Elimina los backups `.dump` más antiguos que `-RetentionDays` (default 30;
  usá `0` para conservar todos).

> Los esquemas internos de Supabase (`auth`, `storage`, `realtime`, `vault`,
> `graphql`, `extensions`) no forman parte de este backup lógico y no se
> restauran en un PostgreSQL local. Para un backup completo de la plataforma
> Supabase, usar los backups gestionados por Supabase.

### 3.3 Verificación mínima del backup

```powershell
Get-FileHash "$env:USERPROFILE\SistemaGestionBackups\<archivo>.dump" -Algorithm SHA256
Get-Content "$env:USERPROFILE\SistemaGestionBackups\<archivo>.dump.sha256"
```

Los hashes deben coincidir.

---

### 3.4 Verificación read-only de Fase 3 en producción

El script también puede ejecutar la verificación de solo lectura sobre la base
de producción:

```powershell
.\scripts\backup-restore-postgres.ps1 `
  -Action Verify `
  -ConnectionStringFile "$env:USERPROFILE\.sg\prod.txt"
```

Ejecuta `scripts/verify-phase3.sql` y muestra:

- fila de la migración `20261203224912_AddComprasYPagosProveedores`;
- permisos 42-50 (esperado: 9);
- asignaciones rol-permiso (esperado: 27);
- secuencia `CompraNumeroSeq`;
- tablas `Compras`, `CompraDetalles`, `CompraHistoriales`, `PagosProveedor`.

No escribe nada.

---

### 3.5 Programar el backup diario (Windows Task Scheduler)

1. Crear la carpeta de destino:

```powershell
New-Item -ItemType Directory -Force -Path "$env:USERPROFILE\SistemaGestionBackups" | Out-Null
```

2. Abrir **Task Scheduler** → **Create Task**.
3. **General**:
   - Nombre: `SistemaGestion - Backup PostgreSQL`.
   - Marcar **Run whether user is logged on or not**.
   - Marcar **Run with highest privileges** solo si la carpeta destino lo requiere.
4. **Triggers** → **New**:
   - Daily.
   - Hora: `03:00`.
   - Enabled.
5. **Actions** → **New**:
   - Action: **Start a program**.
   - Program/script: `powershell.exe`.
   - Add arguments:

```text
-NoProfile -ExecutionPolicy Bypass -File "C:\Users\corra\source\repos\SistemaGestionI\scripts\backup-restore-postgres.ps1" -Action Backup -ConnectionStringFile "C:\Users\corra\.sg\prod.txt" -OutputDir "C:\Users\corra\SistemaGestionBackups" -RetentionDays 30 -Schema public
```

   - Start in:

```text
C:\Users\corra\source\repos\SistemaGestionI
```

6. **Conditions**: desmarcar “Start the task only if the computer is on AC power” si es notebook; marcar “Wake the computer to run this task” si el equipo lo soporta.
7. **Settings**: marcar “If the task fails, restart every 10 minutes” y limitar a 3 intentos.
8. Guardar con la contraseña del usuario.
9. Probar: clic derecho sobre la tarea → **Run**. Verificar que aparezca un nuevo `.dump` y su `.sha256` en la carpeta.

> Importante: si la PC está apagada a las 03:00, la tarea no se ejecuta.
> Para una rutina realmente confiable, el backup debe correr en un equipo
> siempre encendido (servidor/NAS/Raspberry Pi) o en un cron cloud. Windows
> Task Scheduler sirve como solución inicial, no como garantía absoluta.

Para una prueba de restore trimestral: restaurar el último `.dump` en una base
local nueva, ejecutar `scripts/verify-phase3.sql` y verificar `/health` contra
esa base. Registrar fecha y resultado.

---

## 4. Restore de PostgreSQL

### 4.1 Regla de oro

**Nunca restaurar directamente sobre producción.** El procedimiento correcto es:

1. Crear una base nueva vacía (local o staging).
2. Restaurar allí.
3. Verificar esquema, migraciones y datos.
4. Recién entonces decidir un corte controlado.

### 4.2 Crear la base destino

```powershell
createdb -h localhost -p 5432 -U postgres sistema_gestion_restore
```

### 4.3 Restaurar

```powershell
.\scripts\backup-restore-postgres.ps1 `
  -Action Restore `
  -BackupFile "$env:USERPROFILE\SistemaGestionBackups\<archivo>.dump" `
  -ConnectionString "Host=localhost;Port=5432;Database=sistema_gestion_restore;Username=postgres;Password=<password>" `
  -Confirm RESTAURAR
```

Por seguridad, el script rechaza destinos remotos salvo que se pase
`-AllowRemote`.

El restore no borra objetos existentes salvo que se pase `-Clean`. Si el
backup se generó con `-Schema public`, la base nueva ya tiene el esquema
`public` y `pg_restore` puede fallar con `schema "public" already exists`.
En una base vacía, pasá `-Clean` de forma segura para que el restore recree
ese esquema. No uses `-Clean` sobre una base con datos que quieras conservar.

### 4.4 Verificación posterior

```sql
SELECT count(*) FROM "__EFMigrationsHistory";
SELECT "MigrationId" FROM "__EFMigrationsHistory"
WHERE "MigrationId" = '20261203224912_AddComprasYPagosProveedores';
SELECT count(*) FROM "Permisos" WHERE "Id" BETWEEN 42 AND 50;
SELECT count(*) FROM "RolPermisos" WHERE "PermisoId" BETWEEN 42 AND 50;
SELECT last_value FROM "CompraNumeroSeq";
```

Después:

```powershell
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Port=5432;Database=sistema_gestion_restore;Username=postgres;Password=<password>'
dotnet test SistemaGestion.sln
```

O levantar la API contra esa base y verificar `/health`.

---

## 5. Backup de Supabase Storage (imágenes)

`pg_dump` **no** incluye los archivos del bucket. Para respaldar imágenes:

### 5.1 Opción A — Supabase Dashboard

1. Supabase → Storage → bucket `productos`.
2. Descargar la carpeta completa (o los archivos necesarios).
3. Guardar fuera del repositorio, junto al backup de PostgreSQL.

### 5.2 Opción B — por rutas de la base

El bucket es público, así que se pueden descargar los objetos por URL pública.
Las rutas están en `ProductoImagenes.Path` y `TrabajoRealizadoImagenes.Path`.

```powershell
# 1. Obtener las rutas desde PostgreSQL (sin imprimir credenciales)
psql -h <host> -p 5432 -U <user> -d <db> -tAc 'SELECT "Path" FROM "ProductoImagenes" UNION SELECT "Path" FROM "TrabajoRealizadoImagenes";' |
  Set-Content "$env:USERPROFILE\SistemaGestionBackups\storage-paths.txt"

# 2. Descargar cada objeto
$base = 'https://qwhjpddlvfyzhmzpiwbm.supabase.co'
$bucket = 'productos'
$dest = "$env:USERPROFILE\SistemaGestionBackups\storage"
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Get-Content "$env:USERPROFILE\SistemaGestionBackups\storage-paths.txt" | ForEach-Object {
  $path = $_.Trim()
  if (-not $path) { return }
  $target = Join-Path $dest ($path -replace '/', '\')
  New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
  Invoke-WebRequest -Uri "$base/storage/v1/object/public/$bucket/$path" -OutFile $target
}
```

### 5.3 Restore de Storage

Subir los archivos al bucket `productos` conservando exactamente el `Path`.
Si se usa otro proyecto Supabase, actualizar `SUPABASE_URL` y la secret key en
Render, y redeployar la API.

---

## 6. Procedimiento de restore completo (base + imágenes)

1. Crear base destino vacía.
2. Restaurar el `.dump` con el script.
3. Verificar migraciones, permisos y secuencia.
4. Descargar/restaurar los objetos del bucket en la misma estructura de rutas.
5. Configurar una API de staging contra esa base y ese bucket.
6. Verificar `/health`, catálogo, showroom y una imagen pública.
7. Solo después evaluar el corte de producción.

---

## 7. Prueba de restore local realizada

Para validar el procedimiento sin tocar producción:

- Se levantó un PostgreSQL local aislado en `localhost:5432`.
- Se generó un backup de `sistema_gestion_dev` con el script.
- Se restauró en una base nueva `sistema_gestion_restore`.
- Se verificaron migraciones, permisos y secuencia.
- Se eliminó la base de prueba al finalizar.

Resultado: **restore correcto** (2026-12-06).

| Verificación | Resultado |
|---|---|
| Migraciones restauradas | 20 |
| Migración Fase 3 | 1 fila |
| Permisos 42-50 | 9 |
| RolPermisos 42-50 | 27 |
| Roles | 5 |
| Permisos totales | 50 |
| Secuencia `CompraNumeroSeq` | 1 |
| Tablas Fase 3 | 4 (`Compras`, `CompraDetalles`, `CompraHistoriales`, `PagosProveedor`) |

El backup se generó con `pg_dump --format=custom` y el restore con
`pg_restore --no-owner --no-privileges --exit-on-error`. La base de prueba se
eliminó al finalizar.

---

## 8. Seguridad

- No versionar `.dump`, `.sha256` ni archivos de Storage.
- No imprimir cadenas de conexión ni claves.
- Cifrar el destino de backups.
- Probar el restore antes de necesitarlo.
- Rotar credenciales si un backup o una cadena se expone.
