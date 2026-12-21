using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Advance_Control.Models;
using Advance_Control.Services.EndPointProvider;
using Advance_Control.Services.Logging;

namespace Advance_Control.Services.ConfiguracionEmisor
{
    public class ConfiguracionEmisorService : IConfiguracionEmisorService
    {
        private readonly HttpClient _http;
        private readonly IApiEndpointProvider _endpoints;
        private readonly ILoggingService _logger;

        public ConfiguracionEmisorService(HttpClient http, IApiEndpointProvider endpoints, ILoggingService logger)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _endpoints = endpoints ?? throw new ArgumentNullException(nameof(endpoints));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<ConfiguracionEmisorDto?> ObtenerConfiguracionAsync(int? idEntidad = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor"), idEntidad);
                var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    await _logger.LogErrorAsync(
                        $"Error al obtener configuración del emisor. Status: {response.StatusCode}, Content: {errorContent}",
                        null,
                        "ConfiguracionEmisorService",
                        "ObtenerConfiguracionAsync");
                    return null;
                }

                return await response.Content.ReadFromJsonAsync<ConfiguracionEmisorDto>(cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al obtener configuración del emisor", ex, "ConfiguracionEmisorService", "ObtenerConfiguracionAsync");
                return null;
            }
        }

        public async Task<CsdEmisorEstadoDto> ObtenerEstadoCsdAsync(int? idEntidad = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "csd"), idEntidad);
                var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    await _logger.LogErrorAsync(
                        $"Error al obtener estado del CSD. Status: {response.StatusCode}, Content: {errorContent}",
                        null,
                        "ConfiguracionEmisorService",
                        "ObtenerEstadoCsdAsync");
                    return new CsdEmisorEstadoDto { Cargado = false, Vigente = false };
                }

                var estado = await response.Content.ReadFromJsonAsync<CsdEmisorEstadoDto>(cancellationToken: cancellationToken).ConfigureAwait(false);
                return estado ?? new CsdEmisorEstadoDto { Cargado = false, Vigente = false };
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al obtener estado del CSD", ex, "ConfiguracionEmisorService", "ObtenerEstadoCsdAsync");
                return new CsdEmisorEstadoDto { Cargado = false, Vigente = false };
            }
        }

        public async Task<CsdUploadResultDto> GuardarCsdAsync(int idEntidad, byte[] certificado, byte[] llavePrivada, string password, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "csd"), idEntidad);

                using var form = new MultipartFormDataContent();
                var certContent = new ByteArrayContent(certificado);
                certContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-x509-ca-cert");
                form.Add(certContent, "certificado", "csd.cer");

                var llaveContent = new ByteArrayContent(llavePrivada);
                llaveContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                form.Add(llaveContent, "llavePrivada", "csd.key");

                form.Add(new StringContent(password), "password");

                var response = await _http.PostAsync(url, form, cancellationToken).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    await _logger.LogWarningAsync(
                        $"API rechazó la carga del CSD. Status: {response.StatusCode}, Content: {errorContent}",
                        "ConfiguracionEmisorService", "GuardarCsdAsync");

                    string mensaje = "No se pudo cargar el CSD.";
                    try
                    {
                        var errorDoc = System.Text.Json.JsonDocument.Parse(errorContent);
                        if (errorDoc.RootElement.TryGetProperty("message", out var msgProp))
                        {
                            mensaje = msgProp.GetString() ?? mensaje;
                        }
                    }
                    catch (System.Text.Json.JsonException) { /* dejar el mensaje genérico */ }

                    return new CsdUploadResultDto { Success = false, Message = mensaje };
                }

                var estado = await response.Content.ReadFromJsonAsync<CsdEmisorEstadoDto>(cancellationToken: cancellationToken).ConfigureAwait(false);
                return new CsdUploadResultDto { Success = true, Estado = estado };
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al cargar el CSD", ex, "ConfiguracionEmisorService", "GuardarCsdAsync");
                return new CsdUploadResultDto { Success = false, Message = "Error de comunicación con el servidor." };
            }
        }

        public async Task<FielEmisorEstadoDto> ObtenerEstadoFielAsync(int? idEntidad = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "fiel"), idEntidad);
                var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    await _logger.LogErrorAsync(
                        $"Error al obtener estado de la FIEL/PFX. Status: {response.StatusCode}, Content: {errorContent}",
                        null,
                        "ConfiguracionEmisorService",
                        "ObtenerEstadoFielAsync");
                    return new FielEmisorEstadoDto { Cargado = false, Vigente = false };
                }

                var estado = await response.Content.ReadFromJsonAsync<FielEmisorEstadoDto>(cancellationToken: cancellationToken).ConfigureAwait(false);
                return estado ?? new FielEmisorEstadoDto { Cargado = false, Vigente = false };
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al obtener estado de la FIEL/PFX", ex, "ConfiguracionEmisorService", "ObtenerEstadoFielAsync");
                return new FielEmisorEstadoDto { Cargado = false, Vigente = false };
            }
        }

        public async Task<FielUploadResultDto> GuardarFielAsync(int idEntidad, byte[] certificado, byte[] llavePrivada, string password, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "fiel"), idEntidad);

                using var form = new MultipartFormDataContent();
                var certContent = new ByteArrayContent(certificado);
                certContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-x509-ca-cert");
                form.Add(certContent, "certificado", "fiel.cer");

                var llaveContent = new ByteArrayContent(llavePrivada);
                llaveContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                form.Add(llaveContent, "llavePrivada", "fiel.key");

                form.Add(new StringContent(password), "password");

                var response = await _http.PostAsync(url, form, cancellationToken).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    await _logger.LogWarningAsync(
                        $"API rechazó la carga de la FIEL. Status: {response.StatusCode}, Content: {errorContent}",
                        "ConfiguracionEmisorService", "GuardarFielAsync");

                    string mensaje = "No se pudo generar el PFX a partir de la FIEL.";
                    try
                    {
                        var errorDoc = System.Text.Json.JsonDocument.Parse(errorContent);
                        if (errorDoc.RootElement.TryGetProperty("message", out var msgProp))
                        {
                            mensaje = msgProp.GetString() ?? mensaje;
                        }
                    }
                    catch (System.Text.Json.JsonException) { /* dejar el mensaje genérico */ }

                    return new FielUploadResultDto { Success = false, Message = mensaje };
                }

                var estado = await response.Content.ReadFromJsonAsync<FielEmisorEstadoDto>(cancellationToken: cancellationToken).ConfigureAwait(false);
                return new FielUploadResultDto { Success = true, Estado = estado };
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al cargar la FIEL", ex, "ConfiguracionEmisorService", "GuardarFielAsync");
                return new FielUploadResultDto { Success = false, Message = "Error de comunicación con el servidor." };
            }
        }

        private static string ConEntidad(string url, int? idEntidad)
            => new Utilities.ApiQueryBuilder().Add("idEntidad", idEntidad).Build(url);

        public async Task<ApiResponse> GuardarCredencialesFelAsync(int idEntidad, string? usuario, string? password, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "fel"), idEntidad);
                using var response = await _http.PutAsJsonAsync(url, new { usuario, password }, cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return new ApiResponse { Success = true, Message = "Cuenta de timbrado guardada" };

                var errorContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var mensaje = "No se pudo guardar la cuenta de timbrado.";
                try
                {
                    using var errorDoc = System.Text.Json.JsonDocument.Parse(errorContent);
                    if (errorDoc.RootElement.TryGetProperty("message", out var msgProp))
                        mensaje = msgProp.GetString() ?? mensaje;
                }
                catch (System.Text.Json.JsonException) { }
                return new ApiResponse { Success = false, Message = mensaje };
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al guardar la cuenta de timbrado", ex, "ConfiguracionEmisorService", "GuardarCredencialesFelAsync");
                return new ApiResponse { Success = false, Message = "Error de comunicación con el servidor." };
            }
        }

        public async Task<(FelTimbresDto? Timbres, string? Error)> ConsultarTimbresAsync(int idEntidad, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "fel", "probar"), idEntidad);
                using var response = await _http.PostAsJsonAsync(url, new { }, cancellationToken).ConfigureAwait(false);
                var contenido = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                {
                    var timbres = System.Text.Json.JsonSerializer.Deserialize<FelTimbresDto>(contenido);
                    return timbres != null ? (timbres, null) : (null, "Respuesta vacía del servidor.");
                }

                var mensaje = "No se pudieron consultar los timbres.";
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(contenido);
                    if (doc.RootElement.TryGetProperty("message", out var m))
                        mensaje = m.GetString() ?? mensaje;
                }
                catch (System.Text.Json.JsonException) { }
                return (null, mensaje);
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al consultar los timbres", ex, "ConfiguracionEmisorService", "ConsultarTimbresAsync");
                return (null, "Error de comunicación con el servidor.");
            }
            catch (System.Text.Json.JsonException ex)
            {
                await _logger.LogErrorAsync("Respuesta ilegible al consultar los timbres", ex, "ConfiguracionEmisorService", "ConsultarTimbresAsync");
                return (null, "El servidor devolvió una respuesta inesperada.");
            }
        }

        public async Task<ApiResponse> ProbarCredencialesFelAsync(int idEntidad, string? usuario, string? password, CancellationToken cancellationToken = default)
        {
            try
            {
                var url = ConEntidad(_endpoints.GetEndpoint("api", "configuracion-emisor", "fel", "probar"), idEntidad);
                using var response = await _http.PostAsJsonAsync(url, new { usuario, password }, cancellationToken).ConfigureAwait(false);
                var contenido = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

                bool valida = false;
                string? mensaje = null;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(contenido);
                    if (doc.RootElement.TryGetProperty("valida", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True)
                        valida = true;
                    if (doc.RootElement.TryGetProperty("mensaje", out var m) || doc.RootElement.TryGetProperty("message", out m))
                        mensaje = m.GetString();
                }
                catch (System.Text.Json.JsonException) { }

                return new ApiResponse
                {
                    Success = response.IsSuccessStatusCode && valida,
                    Message = mensaje ?? (response.IsSuccessStatusCode ? "Bilkon no aceptó la cuenta." : "No se pudo probar la cuenta de timbrado.")
                };
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error de red al probar la cuenta de timbrado", ex, "ConfiguracionEmisorService", "ProbarCredencialesFelAsync");
                return new ApiResponse { Success = false, Message = "Error de comunicación con el servidor." };
            }
        }
    }
}
