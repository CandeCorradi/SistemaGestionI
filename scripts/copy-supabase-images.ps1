<#
.SYNOPSIS
    Copia imágenes entre dos proyectos de Supabase Storage conservando
    exactamente el bucket y la ruta de cada objeto.

.DESCRIPTION
    Pensado para migrar las imágenes del proyecto anterior al proyecto
    definitivo (qwhjpddlvfyzhmzpiwbm) sin sobrescribir nada por accidente.

    Por cada ruta:
      1. Verifica que el bucket exista y sea público en origen y destino.
      2. Lee el objeto de origen (HEAD + GET) y calcula su SHA-256.
      3. Si el objeto ya existe en destino, compara el hash:
         - igual  -> lo omite (ALREADY_OK)
         - distinto -> falla salvo que se use -Force
      4. Sube con x-upsert=false y verifica tamaño, hash y URL pública.

    No modifica PostgreSQL, no borra objetos y no imprime claves.

    Credenciales por variables de entorno (no por parámetros, para que no
    queden en el historial ni en la línea de comandos):

      SUPABASE_SOURCE_URL   URL del proyecto anterior
      SUPABASE_SOURCE_KEY   secret key del proyecto anterior
      SUPABASE_TARGET_URL   URL del proyecto definitivo
      SUPABASE_TARGET_KEY   secret key del proyecto definitivo

    Si SUPABASE_TARGET_URL/KEY no están definidas se usan SUPABASE_URL y
    SUPABASE_SERVICE_ROLE_KEY (las del `.env` local).

.PARAMETER Paths
    Rutas dentro del bucket. Por defecto, las tres imágenes conocidas de
    productos/1.

.PARAMETER Bucket
    Bucket a copiar. Por defecto SUPABASE_STORAGE_BUCKET o "productos".

.PARAMETER Force
    Sobrescribe objetos existentes cuyo contenido difiera.

.PARAMETER DryRun
    Verifica origen y destino pero no sube nada.

.EXAMPLE
    $env:SUPABASE_SOURCE_URL = 'https://vhpnybglnvfnutfpozee.supabase.co'
    $env:SUPABASE_SOURCE_KEY = '<secret del proyecto anterior>'
    $env:SUPABASE_TARGET_URL = 'https://qwhjpddlvfyzhmzpiwbm.supabase.co'
    $env:SUPABASE_TARGET_KEY = '<secret del proyecto nuevo>'
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts/copy-supabase-images.ps1 -DryRun

.NOTES
    PowerShell 5.1+ (Windows). No requiere módulos externos.
#>
[CmdletBinding()]
param(
    [string[]] $Paths = @(
        'productos/1/114510b9d5bf4be3876915e532b0b096.webp',
        'productos/1/9b392a6dc02e4a289213f8da75c5edd5.webp',
        'productos/1/cecabf413e814efcad2e4eed1e59242d.webp'
    ),
    [string] $Bucket = '',
    [switch] $Force,
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
if (-not ('System.Net.Http.HttpClient' -as [type])) {
    Add-Type -AssemblyName System.Net.Http
}

if ([string]::IsNullOrWhiteSpace($Bucket)) {
    if ($env:SUPABASE_STORAGE_BUCKET) { $Bucket = $env:SUPABASE_STORAGE_BUCKET }
    else { $Bucket = 'productos' }
}

function Get-RequiredEnv([string] $Name) {
    $value = [Environment]::GetEnvironmentVariable($Name)
    if ([string]::IsNullOrWhiteSpace($value)) {
        throw "Falta la variable de entorno $Name."
    }
    return $value.Trim()
}

function Get-KeyKind([string] $Key) {
    if ($Key.StartsWith('sb_secret_', [StringComparison]::Ordinal)) { return 'secret' }
    if ($Key.StartsWith('sb_publishable_', [StringComparison]::Ordinal)) { return 'publishable' }
    if ($Key.StartsWith('eyJ', [StringComparison]::Ordinal)) { return 'jwt' }
    return 'unknown'
}

function Assert-UsableKey([string] $Key, [string] $Label) {
    $kind = Get-KeyKind $Key
    if ($kind -eq 'publishable' -or $kind -eq 'unknown') {
        throw "$Label debe ser una secret key (sb_secret_...) o una service_role JWT; se recibió un formato '$kind'."
    }
    return $kind
}

$sourceUrl = (Get-RequiredEnv 'SUPABASE_SOURCE_URL').TrimEnd('/')
$sourceKey = Get-RequiredEnv 'SUPABASE_SOURCE_KEY'

$targetUrl = $env:SUPABASE_TARGET_URL
if ([string]::IsNullOrWhiteSpace($targetUrl)) { $targetUrl = $env:SUPABASE_URL }
if ([string]::IsNullOrWhiteSpace($targetUrl)) { throw 'Falta SUPABASE_TARGET_URL (o SUPABASE_URL).' }
$targetUrl = $targetUrl.Trim().TrimEnd('/')

$targetKey = $env:SUPABASE_TARGET_KEY
if ([string]::IsNullOrWhiteSpace($targetKey)) { $targetKey = $env:SUPABASE_SERVICE_ROLE_KEY }
if ([string]::IsNullOrWhiteSpace($targetKey)) { throw 'Falta SUPABASE_TARGET_KEY (o SUPABASE_SERVICE_ROLE_KEY).' }
$targetKey = $targetKey.Trim()

$sourceKind = Assert-UsableKey $sourceKey 'SUPABASE_SOURCE_KEY'
$targetKind = Assert-UsableKey $targetKey 'SUPABASE_TARGET_KEY'

function Protect-Secret([string] $Text) {
    if ([string]::IsNullOrEmpty($Text)) { return $Text }
    $clean = $Text
    foreach ($secret in @($sourceKey, $targetKey)) {
        if (-not [string]::IsNullOrEmpty($secret)) {
            $clean = $clean.Replace($secret, '***')
        }
    }
    return $clean
}

function New-StorageClient([string] $BaseUrl, [string] $Key) {
    $client = [System.Net.Http.HttpClient]::new()
    $client.Timeout = [TimeSpan]::FromSeconds(120)
    $null = $client.DefaultRequestHeaders.TryAddWithoutValidation('apikey', $Key)
    if ((Get-KeyKind $Key) -eq 'jwt') {
        $client.DefaultRequestHeaders.Authorization =
            [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Key)
    }
    return $client
}

function Invoke-StorageRequest {
    param(
        [System.Net.Http.HttpClient] $Client,
        [string] $Method,
        [string] $Url,
        [byte[]] $Body = $null,
        [string] $ContentType = $null,
        [hashtable] $Headers = @{}
    )

    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::new($Method), $Url)

    try {
        foreach ($name in $Headers.Keys) {
            $null = $request.Headers.TryAddWithoutValidation($name, [string]$Headers[$name])
        }

        if ($null -ne $Body) {
            $request.Content = [System.Net.Http.ByteArrayContent]::new($Body)
            if (-not [string]::IsNullOrWhiteSpace($ContentType)) {
                $request.Content.Headers.ContentType =
                    [System.Net.Http.Headers.MediaTypeHeaderValue]::new($ContentType)
            }
        }

        $response = $Client.SendAsync(
            $request,
            [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead
        ).GetAwaiter().GetResult()

        try {
            [byte[]] $bytes = @()
            if ($null -ne $response.Content) {
                $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
            }

            $contentType = $null
            $contentLength = $null
            if ($null -ne $response.Content) {
                if ($null -ne $response.Content.Headers.ContentType) {
                    $contentType = $response.Content.Headers.ContentType.MediaType
                }
                $contentLength = $response.Content.Headers.ContentLength
            }

            return [pscustomobject]@{
                Status      = [int] $response.StatusCode
                Bytes       = $bytes
                ETag        = if ($null -ne $response.Headers.ETag) { $response.Headers.ETag.Tag } else { $null }
                ContentType = $contentType
                Length      = $contentLength
                BodyText    = if ($bytes.Length -gt 0) { [System.Text.Encoding]::UTF8.GetString($bytes) } else { '' }
            }
        }
        finally {
            $response.Dispose()
        }
    }
    finally {
        $request.Dispose()
    }
}

function Get-Sha256Hex([byte[]] $Bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}

function Assert-PublicBucket {
    param(
        [System.Net.Http.HttpClient] $Client,
        [string] $BaseUrl,
        [string] $Label
    )

    $response = Invoke-StorageRequest -Client $Client -Method 'GET' -Url "$BaseUrl/storage/v1/bucket"
    if ($response.Status -ne 200) {
        $hint = ''
        if ($response.Status -in @(400, 401, 403)) {
            $hint = ' Verificá que la key pertenezca al proyecto indicado por la URL.'
        }
        throw "No se pudo listar los buckets de $Label (HTTP $($response.Status)): $(Protect-Secret $response.BodyText)$hint"
    }

    $buckets = $response.BodyText | ConvertFrom-Json
    $items = if ($buckets -is [System.Array]) { $buckets } else { @($buckets) }
    $info = $items | Where-Object { $_.name -eq $Bucket } | Select-Object -First 1
    if ($null -eq $info) {
        throw "El bucket '$Bucket' no existe en $Label."
    }

    Write-Host ("Bucket {0}: '{1}' público={2} límite={3} bytes" -f $Label, $Bucket, $info.public, $info.file_size_limit)
    if ($info.public -ne $true) {
        throw "El bucket '$Bucket' de $Label no es público. La API construye URLs públicas sin firmar."
    }
}

$sourceClient = New-StorageClient $sourceUrl $sourceKey
$targetClient = New-StorageClient $targetUrl $targetKey
$publicClient = [System.Net.Http.HttpClient]::new()

try {
    Write-Host "Origen : $sourceUrl (key=$sourceKind)"
    Write-Host "Destino: $targetUrl (key=$targetKind)"
    if ($DryRun) { Write-Host 'Modo: DryRun (no se sube nada)' -ForegroundColor Yellow }
    if ($Force) { Write-Host 'Modo: Force (puede sobrescribir objetos distintos)' -ForegroundColor Yellow }

    Assert-PublicBucket -Client $sourceClient -BaseUrl $sourceUrl -Label 'origen'
    Assert-PublicBucket -Client $targetClient -BaseUrl $targetUrl -Label 'destino'

    $results = @()
    $hasFailures = $false

    foreach ($rawPath in $Paths) {
        $path = $rawPath.Trim().TrimStart('/')
        $sourceObjectUrl = "$sourceUrl/storage/v1/object/$Bucket/$path"
        $targetObjectUrl = "$targetUrl/storage/v1/object/$Bucket/$path"
        $publicObjectUrl = "$targetUrl/storage/v1/object/public/$Bucket/$path"

        Write-Host ''
        Write-Host "-> $path"

        try {
            $sourceHead = Invoke-StorageRequest -Client $sourceClient -Method 'HEAD' -Url $sourceObjectUrl
            if ($sourceHead.Status -ne 200) {
                throw "No existe en origen (HTTP $($sourceHead.Status))."
            }

            $source = Invoke-StorageRequest -Client $sourceClient -Method 'GET' -Url $sourceObjectUrl
            if ($source.Status -ne 200 -or $source.Bytes.Length -eq 0) {
                throw "No se pudo leer el objeto de origen (HTTP $($source.Status))."
            }

            $sourceHash = Get-Sha256Hex $source.Bytes
            if ($null -ne $sourceHead.Length -and [int64]$sourceHead.Length -ne $source.Bytes.Length) {
                throw "Tamaño incoherente en origen (HEAD=$($sourceHead.Length) GET=$($source.Bytes.Length))."
            }

            $targetHead = Invoke-StorageRequest -Client $targetClient -Method 'HEAD' -Url $targetObjectUrl
            $existsInTarget = $targetHead.Status -eq 200
            $status = 'COPIED'

            if ($existsInTarget) {
                $target = Invoke-StorageRequest -Client $targetClient -Method 'GET' -Url $targetObjectUrl
                $targetHash = if ($target.Status -eq 200) { Get-Sha256Hex $target.Bytes } else { $null }

                if ($targetHash -eq $sourceHash) {
                    $status = 'ALREADY_OK'
                }
                elseif (-not $Force) {
                    throw ("Ya existe en destino con contenido distinto " +
                        "(sha256 destino=$targetHash, origen=$sourceHash). " +
                        'Usá -Force sólo si querés reemplazarlo.')
                }
                else {
                    $status = 'OVERWRITTEN'
                }
            }

            if ($DryRun -and $status -ne 'ALREADY_OK') {
                $status = "WOULD_$status"
            }
            elseif ($status -ne 'ALREADY_OK') {
                $upsert = if ($status -eq 'OVERWRITTEN') { 'true' } else { 'false' }
                $contentType = if (-not [string]::IsNullOrWhiteSpace($source.ContentType)) {
                    $source.ContentType
                } else {
                    'application/octet-stream'
                }

                $upload = Invoke-StorageRequest `
                    -Client $targetClient `
                    -Method 'POST' `
                    -Url $targetObjectUrl `
                    -Body $source.Bytes `
                    -ContentType $contentType `
                    -Headers @{ 'x-upsert' = $upsert }

                if ($upload.Status -lt 200 -or $upload.Status -ge 300) {
                    throw "La subida falló (HTTP $($upload.Status)): $(Protect-Secret $upload.BodyText)"
                }

                $verifyHead = Invoke-StorageRequest -Client $targetClient -Method 'HEAD' -Url $targetObjectUrl
                if ($verifyHead.Status -ne 200) {
                    throw "El objeto no aparece en destino después de subirlo (HTTP $($verifyHead.Status))."
                }
                if ($null -ne $verifyHead.Length -and [int64]$verifyHead.Length -ne $source.Bytes.Length) {
                    throw "Tamaño distinto en destino (HEAD=$($verifyHead.Length) origen=$($source.Bytes.Length))."
                }

                $public = Invoke-StorageRequest -Client $publicClient -Method 'GET' -Url $publicObjectUrl
                if ($public.Status -ne 200) {
                    throw "La URL pública no responde 200 (HTTP $($public.Status)). Revisá que el bucket sea público."
                }

                $publicHash = Get-Sha256Hex $public.Bytes
                if ($publicHash -ne $sourceHash) {
                    throw "El contenido servido por la URL pública no coincide (sha256 $publicHash vs $sourceHash)."
                }
            }

            $results += [pscustomobject]@{
                Path   = $path
                Status = $status
                Bytes  = $source.Bytes.Length
                Sha256 = $sourceHash
            }
            Write-Host ("   {0} ({1} bytes, sha256={2})" -f $status, $source.Bytes.Length, $sourceHash) -ForegroundColor Green
        }
        catch {
            $hasFailures = $true
            $message = Protect-Secret $_.Exception.Message
            $results += [pscustomobject]@{
                Path   = $path
                Status = 'FAILED'
                Bytes  = 0
                Sha256 = ''
            }
            Write-Host "   FAILED: $message" -ForegroundColor Red
        }
    }

    Write-Host ''
    Write-Host 'Resumen:'
    $results | Format-Table -AutoSize | Out-String | Write-Host

    if ($hasFailures) {
        Write-Host 'Hay objetos con error. No se modificó PostgreSQL; revisá el detalle anterior.' -ForegroundColor Red
        exit 1
    }

    Write-Host 'Copia verificada. No se modificó PostgreSQL ni se borró nada del proyecto de origen.' -ForegroundColor Green
    exit 0
}
catch {
    Write-Host ("ERROR: " + (Protect-Secret $_.Exception.Message)) -ForegroundColor Red
    exit 1
}
finally {
    $sourceClient.Dispose()
    $targetClient.Dispose()
    $publicClient.Dispose()
}
