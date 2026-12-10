using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Advance_Control.Models;
using Advance_Control.Services.EndPointProvider;
using Advance_Control.Services.Logging;

namespace Advance_Control.Services.Cartera
{
    public interface ICarteraClientesService
    {
        /// <param name="comparar">"mes", "anio" o null.</param>
        Task<CarteraClientesRespuestaDto> ObtenerAsync(int idEntidad, DateTime fechaCorte, string? comparar, CancellationToken cancellationToken = default);

        Task<CarteraClienteDetalleDto> ObtenerDetalleAsync(int idEntidad, string clave, int? idCliente, DateTime fechaCorte, CancellationToken cancellationToken = default);
    }

    public class CarteraClientesService : ICarteraClientesService
    {
        private readonly HttpClient _http;
        private readonly IApiEndpointProvider _endpoints;
        private readonly ILoggingService _logger;
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        public CarteraClientesService(HttpClient http, IApiEndpointProvider endpoints, ILoggingService logger)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _endpoints = endpoints ?? throw new ArgumentNullException(nameof(endpoints));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<CarteraClientesRespuestaDto> ObtenerAsync(int idEntidad, DateTime fechaCorte, string? comparar, CancellationToken cancellationToken = default)
        {
            var url = _endpoints.GetEndpoint("api", "cartera-clientes")
                + $"?idEntidad={idEntidad}&fecha={fechaCorte:yyyy-MM-dd}&comparar={Uri.EscapeDataString(comparar ?? string.Empty)}";
            try
            {
                return await _http.GetFromJsonAsync<CarteraClientesRespuestaDto>(url, JsonOptions, cancellationToken).ConfigureAwait(false)
                    ?? new CarteraClientesRespuestaDto();
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error al consultar la cartera de clientes", ex, nameof(CarteraClientesService), nameof(ObtenerAsync));
                throw new InvalidOperationException("No se pudo consultar la cartera de clientes en el servidor.", ex);
            }
        }

        public async Task<CarteraClienteDetalleDto> ObtenerDetalleAsync(int idEntidad, string clave, int? idCliente, DateTime fechaCorte, CancellationToken cancellationToken = default)
        {
            var url = _endpoints.GetEndpoint("api", "cartera-clientes", "detalle")
                + $"?idEntidad={idEntidad}&clave={Uri.EscapeDataString(clave)}&fecha={fechaCorte:yyyy-MM-dd}"
                + (idCliente is int id ? $"&idCliente={id}" : string.Empty);
            try
            {
                return await _http.GetFromJsonAsync<CarteraClienteDetalleDto>(url, JsonOptions, cancellationToken).ConfigureAwait(false)
                    ?? new CarteraClienteDetalleDto();
            }
            catch (HttpRequestException ex)
            {
                await _logger.LogErrorAsync("Error al consultar el detalle de cartera del cliente", ex, nameof(CarteraClientesService), nameof(ObtenerDetalleAsync));
                throw new InvalidOperationException("No se pudo consultar el detalle del cliente en el servidor.", ex);
            }
        }
    }
}
