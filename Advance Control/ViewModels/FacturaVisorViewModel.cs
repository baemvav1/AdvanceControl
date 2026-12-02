using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Advance_Control.Models;
using Advance_Control.Services.Facturas;

namespace Advance_Control.ViewModels
{
    /// <summary>
    /// ViewModel del visor de factura (grupo Financiero) -- reemplaza a FacturasPage/
    /// DetailFacturaWindow como pantalla de detalle de una factura, abierto desde
    /// <see cref="Views.Windows.FacturaVisorWindow"/>. Nacio como prototipo hardcodeado a la
    /// factura 962; el mecanismo de carga siempre fue generico (por id de factura), solo faltaba
    /// que algo distinto de Page_Loaded se lo pasara.
    /// </summary>
    public class FacturaVisorViewModel : INotifyPropertyChanged
    {
        private readonly IFacturaService _facturaService;
        private readonly IFacturaPdfService _facturaPdfService;
        private readonly IComplementoPagoPdfService _complementoPagoPdfService;

        private int? _idFacturaActual;
        private bool _isLoading;
        private string? _errorMessage;
        private string? _successMessage;
        private FacturaResumenDto? _factura;
        private FacturaDetalleDto? _detalle;
        private string? _pdfPath;

        public FacturaVisorViewModel(IFacturaService facturaService, IFacturaPdfService facturaPdfService, IComplementoPagoPdfService complementoPagoPdfService)
        {
            _facturaService = facturaService ?? throw new ArgumentNullException(nameof(facturaService));
            _facturaPdfService = facturaPdfService ?? throw new ArgumentNullException(nameof(facturaPdfService));
            _complementoPagoPdfService = complementoPagoPdfService ?? throw new ArgumentNullException(nameof(complementoPagoPdfService));
        }

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                if (SetProperty(ref _errorMessage, value))
                {
                    OnPropertyChanged(nameof(HasError));
                }
            }
        }

        public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

        public string? SuccessMessage
        {
            get => _successMessage;
            private set
            {
                if (SetProperty(ref _successMessage, value))
                {
                    OnPropertyChanged(nameof(HasSuccess));
                }
            }
        }

        public bool HasSuccess => !string.IsNullOrWhiteSpace(SuccessMessage);

        /// <summary>Descarta el aviso de error (el usuario cerró el InfoBar).</summary>
        public void LimpiarError() => ErrorMessage = null;

        /// <summary>Descarta el aviso de éxito (el usuario cerró el InfoBar).</summary>
        public void LimpiarExito() => SuccessMessage = null;

        public FacturaResumenDto? Factura
        {
            get => _factura;
            private set
            {
                if (SetProperty(ref _factura, value))
                {
                    OnPropertyChanged(nameof(ClienteTexto));
                    OnPropertyChanged(nameof(FolioTexto));
                    OnPropertyChanged(nameof(EstadoTexto));
                    OnPropertyChanged(nameof(EsCancelada));
                    OnPropertyChanged(nameof(PermiteMovimientosFinancieros));
                    OnPropertyChanged(nameof(OpacidadFinanciera));
                    OnPropertyChanged(nameof(TieneOperacion));
                    OnPropertyChanged(nameof(VerOperacionTooltip));
                }
            }
        }

        /// <summary>La factura está vinculada a una operación (habilita el botón de la lupa).</summary>
        public bool TieneOperacion => Factura?.IdOperacion is > 0;

        public string VerOperacionTooltip => TieneOperacion
            ? $"Abrir la operación vinculada ({Factura!.IdOperacion})"
            : "La factura no está vinculada a ninguna operación";

        /// <summary>Muestra los botones del comprobante de cancelación (descargar y enviar).</summary>
        public bool EsCancelada => Factura?.Cancelada == true;

        /// <summary>
        /// Una factura cancelada ya no admite abonos, complementos ni cancelación: se apagan los
        /// paneles de Datos financieros y de Complementos/Pagos.
        /// </summary>
        public bool PermiteMovimientosFinancieros => Factura != null && !Factura.Cancelada;

        public double OpacidadFinanciera => EsCancelada ? 0.45 : 1.0;

        /// <summary>Ruta del PDF ya generado en disco (misma mecánica que <see cref="IFacturaPdfService"/> usa hoy: QuestPDF escribe a Documentos\Advance Control\Facturas).</summary>
        public string? PdfPath
        {
            get => _pdfPath;
            private set
            {
                if (SetProperty(ref _pdfPath, value))
                {
                    OnPropertyChanged(nameof(HasPdf));
                }
            }
        }

        public bool HasPdf => !string.IsNullOrWhiteSpace(PdfPath);

        /// <summary>Complementos de pago (CFDI) ya timbrados que documentan abonos de esta factura.</summary>
        public ObservableCollection<ComplementoPagoRelacionadoDto> ComplementosRelacionados { get; } = new();

        /// <summary>
        /// Todos los abonos de esta factura (pestaña "Pagos"), incluidos los capturados a mano que
        /// aún no se concilian con un movimiento bancario.
        /// </summary>
        public ObservableCollection<AbonoFacturaDto> Pagos { get; } = new();

        /// <summary>
        /// Abonos que se informan al cliente en el correo de historial: los ya ligados a un
        /// movimiento bancario y los pagos en efectivo -- excluye los pendientes de conciliar.
        /// </summary>
        public ObservableCollection<AbonoFacturaDto> PagosConfirmados { get; } = new();

        public string ClienteTexto => Factura?.ReceptorNombre ?? "Sin cliente";

        public string FolioTexto => Factura?.FolioTitulo ?? string.Empty;

        /// <summary>
        /// Saldo insoluto real según el último Complemento de Pago timbrado (el que documenta la
        /// parcialidad más reciente) -- null si la factura no tiene ningún complemento ligado, en
        /// cuyo caso se cae de vuelta a los campos internos (abonos_factura / SaldoPendiente). Es
        /// necesario porque una factura pagada solo vía Complementos de Pago reales (sin usar nunca
        /// "Registrar abono") tiene TotalAbonado/SaldoPendiente en 0/Total: esos campos solo
        /// reflejan control interno, no lo que ya documentan los CFDI de pago timbrados.
        /// </summary>
        private decimal? RestanteSegunComplementos =>
            ComplementosRelacionados.Count == 0
                ? null
                : ComplementosRelacionados.OrderByDescending(c => c.NumParcialidad).First().ImpSaldoInsoluto;

        public string PagadoTexto
        {
            get
            {
                if (Factura == null)
                {
                    return string.Empty;
                }

                var restante = RestanteSegunComplementos;
                return restante.HasValue
                    ? (Factura.Total - restante.Value).ToString("C2", new CultureInfo("es-MX"))
                    : Factura.TotalAbonadoTexto;
            }
        }

        public string RestanteTexto
        {
            get
            {
                if (Factura == null)
                {
                    return string.Empty;
                }

                var restante = RestanteSegunComplementos;
                return restante.HasValue
                    ? restante.Value.ToString("C2", new CultureInfo("es-MX"))
                    : Factura.SaldoPendienteTexto;
            }
        }

        /// <summary>
        /// Variante de estatus de pago específica para este visor: distingue "Abierta" (sin
        /// ningún abono todavía) de "Parcialmente pagada" (con abono pero saldo pendiente > 0),
        /// a diferencia de FacturaResumenDto.EstadoPagoTexto que solo tiene 3 valores genéricos.
        /// Considera tanto abonos internos como Complementos de Pago reales.
        /// </summary>
        public string EstadoTexto
        {
            get
            {
                if (Factura == null)
                {
                    return string.Empty;
                }

                if (Factura.Cancelada)
                {
                    return "Cancelada";
                }

                var restanteComplementos = RestanteSegunComplementos;
                var restante = restanteComplementos ?? Factura.SaldoPendiente;

                if (Factura.Finiquito == true || restante <= 0)
                {
                    return "Pagada";
                }

                var tieneAlgunPago = restanteComplementos.HasValue || Factura.NumeroAbonos > 0;
                return tieneAlgunPago ? "Parcialmente pagada" : "Abierta";
            }
        }

        /// <summary>
        /// Se usa cuando la página se navega sin una factura (ej. entrando directo por el navbar
        /// de prototipos, sin pasar por el botón "Abrir" de Facturas).
        /// </summary>
        public void MostrarMensajeSinFactura()
        {
            ErrorMessage = "Abre esta pantalla desde Facturas seleccionando una factura.";
        }

        /// <summary>Trae el detalle completo de la factura por su id y genera su PDF.</summary>
        public async Task CargarFacturaAsync(int idFactura)
        {
            _idFacturaActual = idFactura;
            IsLoading = true;
            ErrorMessage = null;
            PdfPath = null;
            Factura = null;
            _detalle = null;
            ComplementosRelacionados.Clear();
            Pagos.Clear();
            PagosConfirmados.Clear();

            try
            {
                var detalle = await _facturaService.ObtenerDetalleFacturaAsync(idFactura);
                if (detalle?.Factura == null)
                {
                    ErrorMessage = "No se pudo consultar el detalle completo de la factura.";
                    return;
                }

                _detalle = detalle;
                Factura = detalle.Factura;
                PdfPath = await _facturaPdfService.GenerarFacturaPdfAsync(detalle);

                foreach (var complemento in detalle.ComplementosRelacionados)
                {
                    ComplementosRelacionados.Add(complemento);
                }

                foreach (var abono in detalle.Abonos)
                {
                    Pagos.Add(abono);
                    if (!abono.PendienteConciliar)
                    {
                        PagosConfirmados.Add(abono);
                    }
                }

                OnPropertyChanged(nameof(PagadoTexto));
                OnPropertyChanged(nameof(RestanteTexto));
                OnPropertyChanged(nameof(EstadoTexto));
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al cargar la factura: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>Recarga la misma factura -- se usa tras cualquier acción que cambie su estado.</summary>
        private Task RecargarAsync() => _idFacturaActual.HasValue ? CargarFacturaAsync(_idFacturaActual.Value) : Task.CompletedTask;

        public Task<string?> ObtenerXmlAsync()
        {
            return Factura == null
                ? Task.FromResult<string?>(null)
                : _facturaService.ObtenerXmlFacturaAsync(Factura.IdFactura);
        }

        /// <summary>Registra un abono interno (control de cobranza, no timbra nada ante el SAT).</summary>
        public async Task<RegistrarAbonoFacturaResponseDto> RegistrarAbonoAsync(RegistrarAbonoFacturaRequestDto request)
        {
            try
            {
                IsLoading = true;
                ErrorMessage = null;
                SuccessMessage = null;

                var resultado = await _facturaService.RegistrarAbonoAsync(request);
                if (resultado.Success)
                {
                    SuccessMessage = string.IsNullOrWhiteSpace(resultado.Message) ? "Abono registrado correctamente." : resultado.Message;
                    await RecargarAsync();
                }
                else
                {
                    ErrorMessage = string.IsNullOrWhiteSpace(resultado.Message) ? "No se pudo registrar el abono." : resultado.Message;
                }

                return resultado;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al registrar el abono: {ex.Message}";
                return new RegistrarAbonoFacturaResponseDto { Success = false, Message = ex.Message };
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>Abonos PPD propias del receptor todavía no incluidos en ningún Complemento de Pago real.</summary>
        public Task<System.Collections.Generic.List<AbonoPendienteComplementoDto>> ObtenerAbonosPendientesComplementoAsync(string receptorRfc)
            => _facturaService.ObtenerAbonosPendientesComplementoAsync(receptorRfc);

        /// <summary>Arma, sella y timbra vía FEL Bilkon un Complemento de Pago real a partir de abonos ya registrados.</summary>
        public async Task<TimbrarResultadoDto> GenerarComplementoPagoAsync(GenerarComplementoPagoRequestDto request)
        {
            try
            {
                IsLoading = true;
                ErrorMessage = null;
                SuccessMessage = null;

                var resultado = await _facturaService.GenerarComplementoPagoAsync(request);
                if (resultado.Success)
                {
                    SuccessMessage = string.IsNullOrWhiteSpace(resultado.Message) ? "Complemento de pago generado y timbrado correctamente." : resultado.Message;
                    await RecargarAsync();
                }
                else
                {
                    ErrorMessage = string.IsNullOrWhiteSpace(resultado.Message) ? "No se pudo generar el complemento de pago." : resultado.Message;
                }

                return resultado;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al generar el complemento de pago: {ex.Message}";
                return new TimbrarResultadoDto { Success = false, Message = ex.Message };
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>
        /// Cancela ante el SAT (vía FEL Bilkon) el CFDI de <paramref name="idFactura"/> -- sirve tanto
        /// para cancelar la factura principal como, pasando el id de un renglón de
        /// <see cref="ComplementosRelacionados"/>, para cancelar un Complemento de Pago específico
        /// (también es una factura en la base de datos). Acción irreversible.
        /// </summary>
        public async Task<CancelarCfdiResponseDto?> CancelarCfdiAsync(int idFactura, CancelarCfdiRequestDto request)
        {
            try
            {
                IsLoading = true;
                ErrorMessage = null;
                SuccessMessage = null;

                var resultado = await _facturaService.CancelarCfdiAsync(idFactura, request);
                if (resultado.Success && resultado.Cancelada)
                {
                    SuccessMessage = "CFDI cancelado ante el SAT.";
                    await RecargarAsync();
                }
                else
                {
                    ErrorMessage = resultado.MensajeResultado ?? resultado.Message ?? "Bilkon no confirmó la cancelación del CFDI.";
                }

                return resultado;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al cancelar el CFDI: {ex.Message}";
                return null;
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>Genera el PDF del comprobante (acuse) de cancelación de la factura cargada.</summary>
        public async Task<string?> GenerarAcuseCancelacionPdfAsync()
        {
            if (_detalle?.Factura == null || !_detalle.Factura.Cancelada)
            {
                ErrorMessage = "Esta factura no está cancelada; no hay comprobante de cancelación.";
                return null;
            }

            try
            {
                ErrorMessage = null;
                return await _facturaPdfService.GenerarAcuseCancelacionPdfAsync(_detalle);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al generar el comprobante de cancelación: {ex.Message}";
                return null;
            }
        }

        /// <summary>Genera el PDF de un Complemento de Pago relacionado (para el botón PDF de cada renglón de la lista).</summary>
        public async Task<string?> GenerarPdfComplementoAsync(int idFacturaComplemento)
        {
            try
            {
                ErrorMessage = null;
                var detalle = await _facturaService.ObtenerComplementoPagoDetalleAsync(idFacturaComplemento);
                if (detalle?.Factura == null)
                {
                    ErrorMessage = "No se encontró el complemento de pago seleccionado.";
                    return null;
                }

                return await _complementoPagoPdfService.GenerarComplementoPagoPdfAsync(detalle);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al generar el PDF del complemento de pago: {ex.Message}";
                return null;
            }
        }

        /// <summary>XML timbrado de un Complemento de Pago relacionado (también es una factura en la base de datos).</summary>
        public async Task<string?> ObtenerXmlComplementoAsync(int idFacturaComplemento)
        {
            try
            {
                ErrorMessage = null;
                var xml = await _facturaService.ObtenerXmlFacturaAsync(idFacturaComplemento);
                if (string.IsNullOrWhiteSpace(xml))
                {
                    ErrorMessage = "El complemento de pago no tiene XML almacenado.";
                    return null;
                }

                return xml;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al consultar el XML del complemento de pago: {ex.Message}";
                return null;
            }
        }

        /// <summary>PDF y XML de un Complemento de Pago, ya listos para adjuntar a un correo (null si falla alguno).</summary>
        public async Task<(string RutaPdf, (string NombreArchivo, byte[] Contenido) Xml)?> PrepararArchivosComplementoAsync(ComplementoPagoRelacionadoDto complemento)
        {
            var rutaPdf = await GenerarPdfComplementoAsync(complemento.IdFacturaComplemento);
            if (rutaPdf == null)
            {
                return null;
            }

            var xml = await ObtenerXmlComplementoAsync(complemento.IdFacturaComplemento);
            if (xml == null)
            {
                return null;
            }

            return (rutaPdf, (NombreArchivo($"ComplementoPago_{complemento.FolioTitulo}", ".xml"), Encoding.UTF8.GetBytes(xml)));
        }

        /// <summary>
        /// Adjuntos del "Enviar historial" además del PDF de la factura: XML de la factura y PDF + XML
        /// de cada Complemento de Pago vigente (los cancelados ante el SAT no se envían). Regresa
        /// también los complementos incluidos para listarlos en el cuerpo del correo.
        /// </summary>
        public async Task<(List<(string NombreArchivo, byte[] Contenido)> Adjuntos, List<ComplementoPagoRelacionadoDto> Complementos)?> PrepararAdjuntosHistorialAsync()
        {
            if (Factura == null)
            {
                return null;
            }

            try
            {
                ErrorMessage = null;
                var adjuntos = new List<(string NombreArchivo, byte[] Contenido)>();
                var incluidos = new List<ComplementoPagoRelacionadoDto>();

                var xmlFactura = await _facturaService.ObtenerXmlFacturaAsync(Factura.IdFactura);
                if (!string.IsNullOrWhiteSpace(xmlFactura))
                {
                    adjuntos.Add((NombreArchivo($"Factura_{FolioTexto}", ".xml"), Encoding.UTF8.GetBytes(xmlFactura)));
                }

                foreach (var complemento in ComplementosRelacionados.OrderBy(c => c.NumParcialidad))
                {
                    var detalle = await _facturaService.ObtenerComplementoPagoDetalleAsync(complemento.IdFacturaComplemento);
                    if (detalle?.Factura == null || detalle.Factura.Cancelada)
                    {
                        continue;
                    }

                    var rutaPdf = await _complementoPagoPdfService.GenerarComplementoPagoPdfAsync(detalle);
                    adjuntos.Add((NombreArchivo($"ComplementoPago_{complemento.FolioTitulo}", ".pdf"), await File.ReadAllBytesAsync(rutaPdf)));

                    var xml = await _facturaService.ObtenerXmlFacturaAsync(complemento.IdFacturaComplemento);
                    if (!string.IsNullOrWhiteSpace(xml))
                    {
                        adjuntos.Add((NombreArchivo($"ComplementoPago_{complemento.FolioTitulo}", ".xml"), Encoding.UTF8.GetBytes(xml)));
                    }

                    incluidos.Add(complemento);
                }

                return (adjuntos, incluidos);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Error al preparar los archivos del historial: {ex.Message}";
                return null;
            }
        }

        private static string NombreArchivo(string nombre, string extension) => nombre.Replace(" ", "_") + extension;

        public event PropertyChangedEventHandler? PropertyChanged;

        private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (Equals(field, value))
            {
                return false;
            }

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        private void OnPropertyChanged(string? propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
