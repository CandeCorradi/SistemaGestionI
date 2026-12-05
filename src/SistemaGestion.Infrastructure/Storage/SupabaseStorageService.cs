using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using SistemaGestion.Application.Abstractions;
using SistemaGestion.Shared.Results;

namespace SistemaGestion.Infrastructure.Storage;

/// <summary>
/// Implementación de <see cref="IStorageService"/> sobre la API REST de
/// Supabase Storage (BR-100: las imágenes viven en el storage, nunca en
/// la base de datos — BR-101). Usa la key del backend y expone los
/// objetos mediante URLs públicas del bucket.
///
/// Supabase cambió el modelo de claves: las nuevas
/// <c>sb_secret_...</c> NO son JWT y deben enviarse sólo en el header
/// <c>apikey</c>; si además se mandan como <c>Authorization: Bearer</c>,
/// la plataforma intenta parsearlas como JWT y responde
/// <c>Invalid Compact JWS</c>. La <c>service_role</c> legacy sí es un
/// JWT y requiere ambos headers. Ver
/// https://supabase.com/docs/guides/getting-started/migrating-to-new-api-keys
/// </summary>
public sealed class SupabaseStorageService : IStorageService, IDisposable
{
    private readonly SupabaseStorageOptions _options;
    private readonly ILogger<SupabaseStorageService> _logger;
    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    public SupabaseStorageService(
        SupabaseStorageOptions options,
        ILogger<SupabaseStorageService> logger,
        HttpClient? httpClient = null)
    {
        _options = options;
        _logger = logger;
        _ownsClient = httpClient is null;
        _client = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        var errors = options.GetConfigurationErrors();
        if (errors.Count > 0)
        {
            // Sólo se registra el tipo de key y los problemas detectados;
            // nunca el valor de la key (AGENTS.md §33/§47).
            _logger.LogWarning(
                "STORAGE_CONFIG_INVALID bucket={Bucket} keyKind={KeyKind} issues={Issues}",
                options.Bucket,
                options.KeyKind,
                string.Join(" | ", errors));
        }
        else
        {
            _logger.LogInformation(
                "STORAGE_CONFIGURED bucket={Bucket} keyKind={KeyKind}",
                options.Bucket,
                options.KeyKind);
        }
    }

    public bool IsConfigured => _options.IsConfigured;

    public string GetPublicUrl(string path)
    {
        // La lectura pública no depende de la key: si la URL y el bucket
        // están configurados, la URL se puede construir aunque la key
        // esté mal, para no ocultar las imágenes ya subidas.
        var baseUrl = _options.BaseUrl;
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(_options.Bucket))
        {
            return string.Empty;
        }

        return $"{baseUrl}/storage/v1/object/public/{_options.Bucket.Trim()}/{path.TrimStart('/')}";
    }

    public async Task<Result> UploadAsync(
        string path,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return Result.Failure(NotConfiguredError());
        }

        try
        {
            using var request = BuildRequest(HttpMethod.Post, $"storage/v1/object/{_options.Bucket}/{path}");

            // No sobrescribir silenciosamente: las rutas nuevas usan GUID,
            // pero un conflicto debe ser un error explícito.
            request.Headers.TryAddWithoutValidation("x-upsert", "false");
            request.Content = new StreamContent(content);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

            var response = await _client.SendAsync(request, cancellationToken);
            var status = response.StatusCode;
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return Result.Success();
            }

            _logger.LogError(
                "STORAGE_UPLOAD_FAILED path={Path} status={Status} detail={Detail}",
                path, (int)status, Truncate(body));

            return Result.Failure(MapUploadError(status, body));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "STORAGE_UPLOAD_ERROR path={Path}", path);
            return Result.Failure(Error.Storage(
                "No se pudo conectar con el almacenamiento de imágenes."));
        }
    }

    public async Task<Result> DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            return Result.Failure(NotConfiguredError());
        }

        try
        {
            using var request = BuildRequest(HttpMethod.Delete, $"storage/v1/object/{_options.Bucket}/{path}");

            var response = await _client.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return Result.Success();
            }

            // Idempotente: un objeto que ya no existe no debe bloquear
            // la limpieza de la referencia en la base de datos.
            if (!IndicatesAuthFailure(response.StatusCode, body)
                && (status == 404 || (status == 400 && IsMissingObject(body))))
            {
                return Result.Success();
            }

            _logger.LogError(
                "STORAGE_DELETE_FAILED path={Path} status={Status} detail={Detail}",
                path, status, Truncate(body));

            return Result.Failure(IndicatesAuthFailure(response.StatusCode, body)
                ? AuthError(status)
                : Error.Storage($"No se pudo eliminar la imagen del almacenamiento (HTTP {status})."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "STORAGE_DELETE_ERROR path={Path}", path);
            return Result.Failure(Error.Storage(
                "No se pudo conectar con el almacenamiento de imágenes."));
        }
    }

    private HttpRequestMessage BuildRequest(HttpMethod method, string relativePath)
    {
        // Defensa en profundidad: aunque la configuración es válida (las
        // URLs con /rest/v1 se rechazan al arrancar), se normaliza la base
        // para no volver a componer rutas con el sufijo de la API.
        var baseUrl = _options.BaseUrl ?? _options.Url!.Trim().TrimEnd('/');
        var request = new HttpRequestMessage(method, $"{baseUrl}/{relativePath}");

        // Ambos tipos de key viajan en `apikey`; sólo el JWT legacy va
        // también en Authorization (las sb_secret_ no son JWT).
        request.Headers.TryAddWithoutValidation("apikey", _options.ServiceRoleKey!.Trim());
        if (_options.KeyKind == SupabaseKeyKind.Jwt)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer", _options.ServiceRoleKey.Trim());
        }

        return request;
    }

    private Error MapUploadError(HttpStatusCode status, string body)
    {
        var code = (int)status;

        if (IndicatesAuthFailure(status, body))
        {
            return AuthError(code);
        }

        if (status == HttpStatusCode.NotFound)
        {
            return Error.Storage(
                $"El bucket '{_options.Bucket}' no existe o no es accesible (HTTP 404). " +
                "Revisá SUPABASE_STORAGE_BUCKET y que el bucket exista.");
        }

        if (code == 413)
        {
            return Error.Storage(
                "La imagen supera el tamaño máximo permitido por el bucket.");
        }

        if (status == HttpStatusCode.Conflict
            || (code == 400 && body.Contains("already exists", StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Storage("Ya existe un archivo con esa ruta en el almacenamiento.");
        }

        return Error.Storage(
            $"No se pudo subir la imagen al almacenamiento (HTTP {code}).");
    }

    private static Error AuthError(int status)
        => Error.Storage(
            $"El almacenamiento rechazó las credenciales (HTTP {status}). " +
            "Verificá que SUPABASE_SERVICE_ROLE_KEY sea la secret key del mismo " +
            "proyecto al que apunta SUPABASE_URL.");

    private Error NotConfiguredError()
    {
        var issues = _options.GetConfigurationErrors();
        var detail = issues.Count == 0 ? string.Empty : " " + string.Join(" ", issues);
        return Error.Storage("El almacenamiento de imágenes no está configurado." + detail);
    }

    /// <summary>
    /// Supabase puede devolver HTTP 400 con un cuerpo 401/403 para claves
    /// no-JWT enviadas en Authorization ("Invalid Compact JWS").
    /// </summary>
    private static bool IndicatesAuthFailure(HttpStatusCode status, string body)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return true;
        }

        if ((int)status != 400)
        {
            return false;
        }

        return body.Contains("JWS", StringComparison.OrdinalIgnoreCase)
               || body.Contains("JWT", StringComparison.OrdinalIgnoreCase)
               || body.Contains("Invalid API key", StringComparison.OrdinalIgnoreCase)
               || body.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsMissingObject(string body)
        => body.Contains("not found", StringComparison.OrdinalIgnoreCase)
           || body.Contains("NoSuchKey", StringComparison.OrdinalIgnoreCase);

    private static string Truncate(string value)
        => value.Length <= 500 ? value : value[..500];

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }
}
