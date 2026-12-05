using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaGestion.Infrastructure.Storage;
using Xunit;

namespace SistemaGestion.Infrastructure.IntegrationTests;

/// <summary>
/// Pruebas unitarias de <see cref="SupabaseStorageService"/> y de la
/// validación de <see cref="SupabaseStorageOptions"/> (AGENTS.md §39).
/// No usan red ni PostgreSQL: el transporte HTTP se reemplaza por un
/// <see cref="HttpMessageHandler"/> en memoria.
/// </summary>
public sealed class SupabaseStorageServiceTests
{
    private const string Url = "https://qwhjpddlvfyzhmzpiwbm.supabase.co";
    private const string Bucket = "productos";
    private const string SecretKey = "sb_secret_clave_de_prueba_no_real_0000000000";

    // ------------------------------------------------------------------
    // Configuración
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(null, Bucket, SecretKey)]
    [InlineData(Url, null, SecretKey)]
    [InlineData(Url, Bucket, null)]
    public void IsConfigured_IsFalse_WhenAVariableIsMissing(
        string? url, string? bucket, string? key)
    {
        var options = new SupabaseStorageOptions
        {
            Url = url,
            Bucket = bucket,
            ServiceRoleKey = key,
        };

        Assert.False(options.IsConfigured);
        Assert.NotEmpty(options.GetConfigurationErrors());
    }

    [Fact]
    public void IsConfigured_IsFalse_ForPublishableKey()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = Bucket,
            ServiceRoleKey = "sb_publishable_abc123",
        };

        Assert.False(options.IsConfigured);
        Assert.Contains(
            options.GetConfigurationErrors(),
            error => error.Contains("publishable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IsConfigured_IsFalse_ForUnknownKeyFormat()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = Bucket,
            ServiceRoleKey = "clave-sin-formato-conocido",
        };

        Assert.False(options.IsConfigured);
        Assert.Contains(
            options.GetConfigurationErrors(),
            error => error.Contains("formato no reconocido", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IsConfigured_IsTrue_ForSecretKey()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = Bucket,
            ServiceRoleKey = SecretKey,
        };

        Assert.True(options.IsConfigured);
        Assert.Equal(SupabaseKeyKind.Secret, options.KeyKind);
        Assert.Empty(options.GetConfigurationErrors());
    }

    [Fact]
    public void IsConfigured_IsTrue_ForLegacyServiceRoleJwt()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = Bucket,
            ServiceRoleKey = BuildJwt(new { role = "service_role", @ref = "qwhjpddlvfyzhmzpiwbm" }),
        };

        Assert.True(options.IsConfigured);
        Assert.Equal(SupabaseKeyKind.Jwt, options.KeyKind);
    }

    [Fact]
    public void IsConfigured_IsFalse_ForAnonJwt()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = Bucket,
            ServiceRoleKey = BuildJwt(new { role = "anon", @ref = "qwhjpddlvfyzhmzpiwbm" }),
        };

        Assert.False(options.IsConfigured);
        Assert.Contains(
            options.GetConfigurationErrors(),
            error => error.Contains("service_role", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IsConfigured_IsFalse_ForJwtFromAnotherProject()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = Bucket,
            ServiceRoleKey = BuildJwt(new { role = "service_role", @ref = "vhpnybglnvfnutfpozee" }),
        };

        Assert.False(options.IsConfigured);
        Assert.Contains(
            options.GetConfigurationErrors(),
            error => error.Contains("otro") || error.Contains("proyecto"));
    }

    [Fact]
    public void IsConfigured_IsFalse_ForBucketWithSlashes()
    {
        var options = new SupabaseStorageOptions
        {
            Url = Url,
            Bucket = "productos/1",
            ServiceRoleKey = SecretKey,
        };

        Assert.False(options.IsConfigured);
        Assert.Contains(
            options.GetConfigurationErrors(),
            error => error.Contains("sin barras", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(Url + "/rest/v1")]
    [InlineData(Url + "/rest/v1/")]
    [InlineData(Url + "/storage/v1")]
    [InlineData(Url + "/storage/v1/")]
    public void IsConfigured_IsFalse_WhenUrlIncludesApiPath(string url)
    {
        var options = new SupabaseStorageOptions
        {
            Url = url,
            Bucket = Bucket,
            ServiceRoleKey = SecretKey,
        };

        Assert.False(options.IsConfigured);
        Assert.Contains(
            options.GetConfigurationErrors(),
            error => error.Contains("/rest/v1", StringComparison.OrdinalIgnoreCase)
                     || error.Contains("raíz", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(Url, Url)]
    [InlineData(Url + "/", Url)]
    [InlineData("  " + Url + "  ", Url)]
    [InlineData(Url + "/rest/v1", Url)]
    [InlineData(Url + "/rest/v1/", Url)]
    [InlineData(Url + "/storage/v1", Url)]
    [InlineData(Url + "/storage/v1/", Url)]
    public void NormalizeBaseUrl_RemovesTrailingSlashAndApiSuffix(
        string url, string expected)
    {
        Assert.Equal(expected, SupabaseStorageOptions.NormalizeBaseUrl(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizeBaseUrl_ReturnsNull_WhenUrlIsMissing(string? url)
    {
        Assert.Null(SupabaseStorageOptions.NormalizeBaseUrl(url));
    }

    // ------------------------------------------------------------------
    // Autenticación
    // ------------------------------------------------------------------

    [Fact]
    public async Task Upload_WithSecretKey_SendsApiKeyOnly()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var service = CreateService(handler);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method.Method);
        Assert.Equal(
            $"{Url}/storage/v1/object/productos/productos/1/a.webp",
            request.Uri.ToString());
        Assert.Equal(SecretKey, request.ApiKey);
        Assert.Null(request.AuthorizationScheme);
        Assert.Equal("false", request.Upsert);
    }

    [Fact]
    public async Task Upload_WithLegacyJwt_AlsoSendsAuthorizationBearer()
    {
        var key = BuildJwt(new { role = "service_role", @ref = "qwhjpddlvfyzhmzpiwbm" });
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var service = CreateService(handler, key);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(key, request.ApiKey);
        Assert.Equal("Bearer", request.AuthorizationScheme);
        Assert.Equal(key, request.AuthorizationParameter);
    }

    // ------------------------------------------------------------------
    // Subida: éxito y errores
    // ------------------------------------------------------------------

    [Fact]
    public async Task Upload_ReturnsStorageError_WhenServiceRejectsCredentials()
    {
        var handler = new StubHandler(_ => Json(
            HttpStatusCode.BadRequest,
            """{"statusCode":403,"error":"Unauthorized","message":"Invalid Compact JWS","code":"AccessDenied"}"""));
        var service = CreateService(handler);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsFailure);
        Assert.Equal("Storage.Error", result.Error.Code);
        Assert.Contains("credenciales", result.Error.Description, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SecretKey, result.Error.Description);
    }

    [Fact]
    public async Task Upload_MapsMissingBucketToClearError()
    {
        var handler = new StubHandler(_ => Json(
            HttpStatusCode.NotFound,
            """{"statusCode":404,"error":"not_found","message":"Bucket not found"}"""));
        var service = CreateService(handler);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsFailure);
        Assert.Contains("bucket", result.Error.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Upload_MapsAlreadyExistsToClearError()
    {
        var handler = new StubHandler(_ => Json(
            HttpStatusCode.BadRequest,
            """{"statusCode":"409","error":"Duplicate","message":"The resource already exists"}"""));
        var service = CreateService(handler);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsFailure);
        Assert.Contains("Ya existe", result.Error.Description);
    }

    [Fact]
    public async Task Upload_MapsExternalServerError()
    {
        var handler = new StubHandler(_ => Json(
            HttpStatusCode.InternalServerError,
            """{"statusCode":500,"message":"boom"}"""));
        var service = CreateService(handler);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsFailure);
        Assert.Contains("HTTP 500", result.Error.Description);
    }

    [Fact]
    public async Task Upload_ReturnsStorageError_WhenServiceIsNotConfigured()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var service = CreateService(handler, key: null);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsFailure);
        Assert.Equal("Storage.Error", result.Error.Code);
        Assert.Contains("SUPABASE_SERVICE_ROLE_KEY", result.Error.Description);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Upload_ReturnsStorageError_WhenNetworkFails()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("sin red"));
        var service = CreateService(handler);

        var result = await service.UploadAsync(
            "productos/1/a.webp",
            new MemoryStream([1, 2, 3]),
            "image/webp");

        Assert.True(result.IsFailure);
        Assert.Contains("conectar", result.Error.Description, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------
    // Eliminación
    // ------------------------------------------------------------------

    [Fact]
    public async Task Delete_UsesObjectEndpointAndSucceeds()
    {
        var handler = new StubHandler(_ => Json(
            HttpStatusCode.OK,
            """{"message":"Successfully deleted"}"""));
        var service = CreateService(handler);

        var result = await service.DeleteAsync("productos/1/a.webp");

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("DELETE", request.Method.Method);
        Assert.Equal(
            $"{Url}/storage/v1/object/productos/productos/1/a.webp",
            request.Uri.ToString());
        Assert.Equal(SecretKey, request.ApiKey);
        Assert.Null(request.AuthorizationScheme);
    }

    [Theory]
    [InlineData(404, """{"statusCode":404,"error":"not_found","message":"Object not found"}""")]
    [InlineData(400, """{"statusCode":404,"error":"not_found","message":"Object not found","code":"NoSuchKey"}""")]
    public async Task Delete_IsIdempotent_WhenObjectDoesNotExist(int status, string body)
    {
        var handler = new StubHandler(_ => Json((HttpStatusCode)status, body));
        var service = CreateService(handler);

        var result = await service.DeleteAsync("productos/1/a.webp");

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Delete_DoesNotHideAuthenticationErrors()
    {
        var handler = new StubHandler(_ => Json(
            HttpStatusCode.BadRequest,
            """{"statusCode":403,"error":"Unauthorized","message":"Invalid Compact JWS"}"""));
        var service = CreateService(handler);

        var result = await service.DeleteAsync("productos/1/a.webp");

        Assert.True(result.IsFailure);
        Assert.Contains("credenciales", result.Error.Description, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------
    // URL pública
    // ------------------------------------------------------------------

    [Fact]
    public void GetPublicUrl_UsesBucketPublicPath()
    {
        var service = CreateService(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        var publicUrl = service.GetPublicUrl("productos/1/a.webp");

        Assert.Equal(
            $"{Url}/storage/v1/object/public/productos/productos/1/a.webp",
            publicUrl);
    }

    [Fact]
    public void GetPublicUrl_NormalizesUrlThatIncludesApiPath()
    {
        var service = CreateService(
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            url: Url + "/rest/v1");

        var publicUrl = service.GetPublicUrl("productos/1/a.webp");

        Assert.Equal(
            $"{Url}/storage/v1/object/public/productos/productos/1/a.webp",
            publicUrl);
    }

    [Fact]
    public void GetPublicUrl_ReturnsEmpty_WhenUrlIsMissing()
    {
        var service = CreateService(
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            url: null);

        Assert.Equal(string.Empty, service.GetPublicUrl("productos/1/a.webp"));
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static SupabaseStorageService CreateService(
        StubHandler handler,
        string? key = SecretKey,
        string? url = Url,
        string? bucket = Bucket)
    {
        var options = new SupabaseStorageOptions
        {
            Url = url,
            Bucket = bucket,
            ServiceRoleKey = key,
        };

        return new SupabaseStorageService(
            options,
            NullLogger<SupabaseStorageService>.Instance,
            new HttpClient(handler));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private static string BuildJwt(object payload)
    {
        static string Encode(string value) => Convert
            .ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        var header = Encode("""{"alg":"HS256","typ":"JWT"}""");
        var body = Encode(JsonSerializer.Serialize(payload));
        return $"{header}.{body}.firma-de-prueba";
    }

    private sealed record RequestSnapshot(
        HttpMethod Method,
        Uri Uri,
        string? ApiKey,
        string? AuthorizationScheme,
        string? AuthorizationParameter,
        string? Upsert);

    private sealed class StubHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<RequestSnapshot> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(new RequestSnapshot(
                request.Method,
                request.RequestUri!,
                request.Headers.TryGetValues("apikey", out var apiKey) ? apiKey.Single() : null,
                request.Headers.Authorization?.Scheme,
                request.Headers.Authorization?.Parameter,
                request.Headers.TryGetValues("x-upsert", out var upsert) ? upsert.Single() : null));

            return Task.FromResult(responder(request));
        }
    }
}
