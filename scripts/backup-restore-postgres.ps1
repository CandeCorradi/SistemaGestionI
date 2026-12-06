#Requires -Version 5.1
<#
.SYNOPSIS
    Backup y restore lógicos de PostgreSQL para el Sistema de Gestión.

.DESCRIPTION
    Backup: genera un archivo custom-format de pg_dump, fuera del repositorio,
    con hash SHA-256 para verificar integridad.

    Restore: restaura un backup en una base destino. Por seguridad, rechaza
    destinos remotos salvo que se pase -AllowRemote, y exige -Confirm RESTAURAR.
    El restore debe hacerse sobre una base vacía o recién creada; no borra
    objetos existentes salvo que se pase -Clean.

    La cadena de conexión se resuelve, en este orden:
      1. -ConnectionString
      2. -ConnectionStringFile (archivo de texto, fuera del repo)
      3. $env:ConnectionStrings__DefaultConnection
      4. $env:DATABASE_CONNECTION_STRING
    Nunca se imprime ni se escribe en disco.

.PARAMETER Action
    Backup o Restore.

.PARAMETER ConnectionString
    Cadena Npgsql o URI de PostgreSQL. Evitá pasarla en el historial del shell.

.PARAMETER ConnectionStringFile
    Archivo con la cadena de conexión. Recomendado para producción.

.PARAMETER OutputDir
    Carpeta de backups. Default: $env:USERPROFILE\SistemaGestionBackups.

.PARAMETER BackupFile
    Archivo .dump a restaurar (solo Restore).

.PARAMETER PgBin
    Carpeta de binarios de PostgreSQL. Si se omite, busca pg_dump/pg_restore
    en PATH y en Program Files.

.PARAMETER Schema
    Esquema a respaldar. Default: public (datos de la aplicación).
    Usá -Schema '' para volcar la base completa (incluye esquemas internos
    de Supabase, que no se restauran en un PostgreSQL local).

.PARAMETER AllowRemote
    Permite restore contra un host remoto. Sin este switch solo acepta
    localhost/127.0.0.1/::1.

.PARAMETER Clean
    Ejecuta pg_restore --clean --if-exists. Puede borrar objetos existentes.

.PARAMETER Confirm
    Debe ser exactamente RESTAURAR para ejecutar un restore.

.PARAMETER RetentionDays
    Días de retención de backups diarios en OutputDir. Default: 30.
    Usá 0 para conservar todos. Solo aplica a Action Backup.

.EXAMPLE
    .\scripts\backup-restore-postgres.ps1 -Action Backup -ConnectionStringFile "$env:USERPROFILE\.sg\prod.txt"

.EXAMPLE
    .\scripts\backup-restore-postgres.ps1 -Action Restore -BackupFile "$env:USERPROFILE\SistemaGestionBackups\sistema_gestion_20261206_030000.dump" -ConnectionString "Host=localhost;Port=5432;Database=sistema_gestion_restore;Username=postgres;Password=<password>" -Confirm RESTAURAR
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Backup', 'Restore', 'Verify')]
    [string]$Action,

    [string]$ConnectionString,

    [string]$ConnectionStringFile,

    [string]$OutputDir = (Join-Path $env:USERPROFILE 'SistemaGestionBackups'),

    [string]$BackupFile,

    [string]$PgBin,

    [string]$Schema = 'public',

    [switch]$AllowRemote,

    [switch]$Clean,

    [string]$Confirm,

    [int]$RetentionDays = 30
)

$ErrorActionPreference = 'Stop'

function Resolve-ConnectionString {
    if ($ConnectionString) {
        return $ConnectionString.Trim()
    }

    if ($ConnectionStringFile) {
        if (-not (Test-Path -LiteralPath $ConnectionStringFile)) {
            throw "No existe el archivo de cadena: $ConnectionStringFile"
        }
        return (Get-Content -LiteralPath $ConnectionStringFile -Raw).Trim()
    }

    if ($env:ConnectionStrings__DefaultConnection) {
        return $env:ConnectionStrings__DefaultConnection.Trim()
    }

    if ($env:DATABASE_CONNECTION_STRING) {
        return $env:DATABASE_CONNECTION_STRING.Trim()
    }

    throw 'No hay cadena de conexión. Usá -ConnectionString, -ConnectionStringFile o una variable de entorno.'
}

function Set-PgEnvironment([string]$cs) {
    $map = @{}
    foreach ($part in ($cs -split ';')) {
        if ([string]::IsNullOrWhiteSpace($part)) { continue }
        $kv = $part -split '=', 2
        if ($kv.Count -ne 2) { continue }
        $map[$kv[0].Trim().ToLowerInvariant()] = $kv[1].Trim()
    }

    if (-not $map.ContainsKey('host')) {
        throw 'La cadena de conexión no contiene Host.'
    }

    $env:PGHOST = $map['host']
    $env:PGPORT = if ($map.ContainsKey('port')) { $map['port'] } else { '5432' }
    $env:PGDATABASE = if ($map.ContainsKey('database')) { $map['database'] } else { 'postgres' }
    $env:PGUSER = if ($map.ContainsKey('username')) { $map['username'] } else { 'postgres' }
    $env:PGPASSWORD = if ($map.ContainsKey('password')) { $map['password'] } else { '' }

    if ($map.ContainsKey('ssl mode')) {
        $ssl = $map['ssl mode'].ToLowerInvariant()
        $env:PGSSLMODE = switch ($ssl) {
            'verifyca' { 'verify-ca' }
            'verifyfull' { 'verify-full' }
            default { $ssl }
        }
    } elseif ($map.ContainsKey('sslmode')) {
        $env:PGSSLMODE = $map['sslmode']
    }

    if ($map.ContainsKey('timeout')) {
        $env:PGCONNECT_TIMEOUT = $map['timeout']
    }

    return [pscustomobject]@{
        Host = $env:PGHOST
        Port = $env:PGPORT
        Database = $env:PGDATABASE
        IsLocal = $env:PGHOST -in @('localhost', '127.0.0.1', '::1')
    }
}

function Find-PgBinary([string]$name) {
    if ($PgBin) {
        $candidate = Join-Path $PgBin "$name.exe"
        if (Test-Path -LiteralPath $candidate) { return $candidate }
        throw "No se encontró $name en $PgBin"
    }

    $cmd = Get-Command $name -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        (Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName "bin\$name.exe" })
    ) | Where-Object { Test-Path -LiteralPath $_ }

    if ($candidates.Count -gt 0) { return $candidates[0] }

    throw "No se encontró $name. Instalá PostgreSQL o pasá -PgBin."
}

$cs = Resolve-ConnectionString
$target = Set-PgEnvironment $cs

if ($Action -eq 'Verify') {
    $psql = Find-PgBinary 'psql'
    $sql = Join-Path $PSScriptRoot 'verify-phase3.sql'
    if (-not (Test-Path -LiteralPath $sql)) {
        throw "No se encontró el SQL de verificación: $sql"
    }

    & $psql -v ON_ERROR_STOP=1 -f $sql
    if ($LASTEXITCODE -ne 0) { throw "psql falló con código $LASTEXITCODE." }

    Write-Output "VERIFY OK"
    Write-Output "Host:    $($target.Host):$($target.Port) / $($target.Database)"
    exit 0
}

if ($Action -eq 'Backup') {
    $pgDump = Find-PgBinary 'pg_dump'
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

    $safeDb = ($target.Database -replace '[^A-Za-z0-9_-]', '_')
    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $file = Join-Path $OutputDir "sistema_gestion_${safeDb}_$stamp.dump"

    $dumpArgs = @('--format=custom', '--no-owner', '--no-privileges')
    if (-not [string]::IsNullOrWhiteSpace($Schema)) {
        $dumpArgs += "--schema=$Schema"
    }
    $dumpArgs += @('--file', $file)

    & $pgDump @dumpArgs
    if ($LASTEXITCODE -ne 0) { throw "pg_dump falló con código $LASTEXITCODE." }

    $hash = Get-FileHash -LiteralPath $file -Algorithm SHA256
    "$($hash.Hash)  $([IO.Path]::GetFileName($file))" |
        Set-Content -LiteralPath "$file.sha256" -Encoding ascii

    $removed = 0
    if ($RetentionDays -gt 0) {
        $cutoff = (Get-Date).AddDays(-$RetentionDays)
        $oldBackups = Get-ChildItem -LiteralPath $OutputDir -Filter 'sistema_gestion_*.dump' -File |
            Where-Object { $_.LastWriteTime -lt $cutoff -and $_.FullName -ne $file }

        foreach ($oldBackup in $oldBackups) {
            Remove-Item -LiteralPath $oldBackup.FullName -Force
            $oldHash = "$($oldBackup.FullName).sha256"
            if (Test-Path -LiteralPath $oldHash) {
                Remove-Item -LiteralPath $oldHash -Force
            }
            $removed++
        }
    }

    Write-Output "BACKUP OK"
    Write-Output "Archivo: $file"
    Write-Output "SHA256:  $($hash.Hash)"
    Write-Output "Host:    $($target.Host):$($target.Port) / $($target.Database)"
    Write-Output "Retención: $removed backup(s) anterior(es) eliminado(s) (días: $RetentionDays)."
    exit 0
}

if ($Action -eq 'Restore') {
    if ($Confirm -ne 'RESTAURAR') {
        throw 'Restore cancelado: pasá -Confirm RESTAURAR para confirmar.'
    }

    if (-not $BackupFile -or -not (Test-Path -LiteralPath $BackupFile)) {
        throw 'Indicá un -BackupFile existente.'
    }

    if (-not $target.IsLocal -and -not $AllowRemote) {
        throw "Restore rechazado: el destino '$($target.Host)' no es local. Usá -AllowRemote solo con autorización explícita."
    }

    $pgRestore = Find-PgBinary 'pg_restore'
    $restoreArgs = @('--no-owner', '--no-privileges', '--exit-on-error', '--dbname', $target.Database)
    if ($Clean) { $restoreArgs += @('--clean', '--if-exists') }
    $restoreArgs += $BackupFile

    & $pgRestore @restoreArgs
    if ($LASTEXITCODE -ne 0) { throw "pg_restore falló con código $LASTEXITCODE." }

    Write-Output "RESTORE OK"
    Write-Output "Backup:  $BackupFile"
    Write-Output "Destino: $($target.Host):$($target.Port) / $($target.Database)"
    exit 0
}
