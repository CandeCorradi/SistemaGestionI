using System.Text.Json;

namespace SistemaGestion.Infrastructure.Storage;

/// <summary>
/// Tipo de credencial de Supabase (2025+): las claves nuevas
/// <c>sb_secret_...</c> / <c>sb_publishable_...</c> NO son JWT, mientras
/// que la <c>service_role</c> legacy sí lo es. El header con el que se
/// envían es distinto (ver <see cref="SupabaseStorageService"/>).
/// </summary>
public enum SupabaseKeyKind
{
    Missing,
    Jwt,
    Secret,
    Publishable,
    Unknown,
}

/// <summary>
/// Configuración del almacenamiento de imágenes en Supabase Storage
/// (BR-100). Se lee de variables de entorno planas del `.env` de la raíz
/// (gitignored, AGENTS.md §46); nunca se persiste en el repositorio.
/// </summary>
public sealed class SupabaseStorageOptions
{
    /// <summary>URL base del proyecto (https://xxx.supabase.co).</summary>
    public string? Url { get; init; }

    /// <summary>Bucket de imágenes (ej. productos).</summary>
    public string? Bucket { get; init; }

    /// <summary>
    /// Secret key del backend (<c>sb_secret_...</c>) o la
    /// <c>service_role</c> legacy (JWT). Sólo del lado del servidor.
    /// </summary>
    public string? ServiceRoleKey { get; init; }

    public SupabaseKeyKind KeyKind => ClassifyKey(ServiceRoleKey);

    /// <summary>
    /// URL raíz del proyecto normalizada: sin barras finales ni sufijos de
    /// API (<c>/rest/v1</c>, <c>/storage/v1</c>). Es la única forma válida
    /// de componer rutas de Storage.
    /// </summary>
    public string? BaseUrl => NormalizeBaseUrl(Url);

    /// <summary>
    /// true sólo si la configuración alcanza para escribir en el bucket.
    /// Para leer URLs públicas no se necesita la key (ver
    /// <see cref="SupabaseStorageService.GetPublicUrl"/>).
    /// </summary>
    public bool IsConfigured => GetConfigurationErrors().Count == 0;

    /// <summary>
    /// Sufijos de API que Supabase publica en su documentación y que NO
    /// forman parte de la URL raíz del proyecto.
    /// </summary>
    private static readonly string[] ApiPathSuffixes = ["/rest/v1", "/storage/v1"];

    /// <summary>
    /// Quita espacios, barras finales y sufijos de API de una URL de
    /// Supabase. Devuelve null si no hay valor.
    /// </summary>
    public static string? NormalizeBaseUrl(string? url)
    {
        var value = url?.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.TrimEnd('/');
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var suffix in ApiPathSuffixes)
            {
                if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    normalized = normalized[..^suffix.Length].TrimEnd('/');
                    changed = true;
                    break;
                }
            }
        }

        return normalized;
    }

    private static bool HasApiPath(Uri uri)
    {
        var path = uri.AbsolutePath.TrimEnd('/');
        foreach (var suffix in ApiPathSuffixes)
        {
            if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Problemas de configuración en lenguaje claro. Nunca incluye el
    /// valor de la key (sólo su tipo), para poder loguearlos sin filtrar
    /// secretos.
    /// </summary>
    public IReadOnlyList<string> GetConfigurationErrors()
    {
        var errors = new List<string>();

        var url = Url?.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            errors.Add("Falta SUPABASE_URL (Project URL de Supabase).");
        }
        else if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                 || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            errors.Add(
                "SUPABASE_URL debe ser una URL absoluta http(s), " +
                "por ejemplo https://<ref>.supabase.co.");
        }
        else if (HasApiPath(uri))
        {
            errors.Add(
                "SUPABASE_URL debe ser la URL raíz del proyecto " +
                "(https://<ref>.supabase.co), sin /rest/v1 ni /storage/v1: " +
                "esos sufijos generan rutas de Storage inválidas.");
        }

        var bucket = Bucket?.Trim();
        if (string.IsNullOrWhiteSpace(bucket))
        {
            errors.Add("Falta SUPABASE_STORAGE_BUCKET (por ejemplo productos).");
        }
        else if (bucket.Contains('/') || bucket.Contains('\\'))
        {
            errors.Add(
                "SUPABASE_STORAGE_BUCKET debe ser el nombre del bucket, " +
                "sin barras (por ejemplo productos).");
        }

        switch (KeyKind)
        {
            case SupabaseKeyKind.Missing:
                errors.Add("Falta SUPABASE_SERVICE_ROLE_KEY (secret key del backend).");
                break;
            case SupabaseKeyKind.Publishable:
                errors.Add(
                    "SUPABASE_SERVICE_ROLE_KEY es una publishable key " +
                    "(sb_publishable_...). El backend necesita la secret key " +
                    "(sb_secret_...).");
                break;
            case SupabaseKeyKind.Unknown:
                errors.Add(
                    "SUPABASE_SERVICE_ROLE_KEY tiene un formato no reconocido. " +
                    "Se espera una secret key (sb_secret_...) o la service_role " +
                    "key legacy (JWT que empieza con eyJ).");
                break;
            case SupabaseKeyKind.Jwt:
                ValidateJwt(url, errors);
                break;
        }

        return errors;
    }

    public static SupabaseKeyKind ClassifyKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return SupabaseKeyKind.Missing;
        }

        var value = key.Trim();
        if (value.StartsWith("sb_secret_", StringComparison.Ordinal))
        {
            return SupabaseKeyKind.Secret;
        }

        if (value.StartsWith("sb_publishable_", StringComparison.Ordinal))
        {
            return SupabaseKeyKind.Publishable;
        }

        if (value.StartsWith("eyJ", StringComparison.Ordinal))
        {
            return SupabaseKeyKind.Jwt;
        }

        return SupabaseKeyKind.Unknown;
    }

    private void ValidateJwt(string? url, List<string> errors)
    {
        var token = ServiceRoleKey!;

        // El JWT legacy incluye el rol y el proyecto: permite detectar dos
        // errores de configuración frecuentes sin llamar a Supabase.
        var role = ReadJwtClaim(token, "role");
        if (role is not null && !string.Equals(role, "service_role", StringComparison.Ordinal))
        {
            errors.Add(
                $"SUPABASE_SERVICE_ROLE_KEY es un JWT con rol '{role}'; " +
                "se requiere la service_role key.");
        }

        var keyProjectRef = ReadJwtClaim(token, "ref");
        var urlProjectRef = GetProjectRef(url);
        if (keyProjectRef is not null
            && urlProjectRef is not null
            && !string.Equals(keyProjectRef, urlProjectRef, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(
                $"SUPABASE_SERVICE_ROLE_KEY pertenece al proyecto '{keyProjectRef}' " +
                $"pero SUPABASE_URL apunta a '{urlProjectRef}'. Usá la key del " +
                "mismo proyecto.");
        }
    }

    /// <summary>
    /// Project ref de una URL de Supabase (https://&lt;ref&gt;.supabase.co).
    /// Devuelve null si la URL no tiene ese formato (self-hosted o custom).
    /// </summary>
    public static string? GetProjectRef(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }

        const string suffix = ".supabase.co";
        var host = uri.Host;
        if (!host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var prefix = host[..^suffix.Length];
        var parts = prefix.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts switch
        {
            [] => null,
            ["db", var projectRef] => projectRef,
            [var projectRef] => projectRef,
            _ => null,
        };
    }

    private static string? ReadJwtClaim(string token, string claim)
    {
        var parts = token.Split('.');
        if (parts.Length < 2)
        {
            return null;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            var remainder = payload.Length % 4;
            payload = remainder switch
            {
                2 => payload + "==",
                3 => payload + "=",
                _ => payload,
            };

            using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
            return document.RootElement.TryGetProperty(claim, out var value)
                   && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }
}
