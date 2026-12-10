using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Advance_Control.Models;
using Advance_Control.Services.Cartera;
using Advance_Control.Services.Entidades;
using Advance_Control.Services.Reportes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Advance_Control.ViewModels
{
    /// <summary>
    /// Cartera de clientes (Dirección): cuántos clientes y elevadores hay, quién debe, quién empeoró
    /// y de quién preocuparse, por razón social y contra una fecha de comparación. Solo dinero.
    /// </summary>
    public class CarteraClientesViewModel : ViewModelBase
    {
        private readonly ICarteraClientesService _service;
        private readonly IEntidadService _entidadService;
        private readonly ICarteraClientesExportService _exportService;

        private CarteraClientesRespuestaDto? _respuesta;
        private bool _inicializado;
        private int _versionDetalle;

        public CarteraClientesViewModel(ICarteraClientesService service, IEntidadService entidadService, ICarteraClientesExportService exportService)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _entidadService = entidadService ?? throw new ArgumentNullException(nameof(entidadService));
            _exportService = exportService ?? throw new ArgumentNullException(nameof(exportService));
        }

        // ── Selección de entidad, fecha y comparación ─────────────────────────────

        public ObservableCollection<EntidadDto> Entidades { get; } = new();

        private EntidadDto? _entidad;
        public EntidadDto? Entidad
        {
            get => _entidad;
            set { if (SetProperty(ref _entidad, value) && _inicializado) _ = CargarAsync(); }
        }

        private DateTimeOffset? _fechaCorte = DateTimeOffset.Now.Date;
        public DateTimeOffset? FechaCorte
        {
            get => _fechaCorte;
            set { if (SetProperty(ref _fechaCorte, value) && _inicializado) _ = CargarAsync(); }
        }

        public IReadOnlyList<string> OpcionesComparar { get; } = new[] { "vs. mes anterior", "vs. inicio de año", "Sin comparar" };

        private int _comparar;
        public int Comparar
        {
            get => _comparar;
            set { if (SetProperty(ref _comparar, value) && _inicializado) _ = CargarAsync(); }
        }

        private string? ClaveComparar => Comparar switch { 0 => "mes", 1 => "anio", _ => null };

        // ── Estado ────────────────────────────────────────────────────────────────

        private bool _isLoading;
        public bool IsLoading { get => _isLoading; set => SetProperty(ref _isLoading, value); }

        private string? _error;
        public string? Error
        {
            get => _error;
            set { if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HayError)); }
        }
        public bool HayError => !string.IsNullOrWhiteSpace(Error);

        private string _subtitulo = string.Empty;
        public string Subtitulo { get => _subtitulo; set => SetProperty(ref _subtitulo, value); }

        private string _encabezadoComparacion = "vs. mes ant.";
        public string EncabezadoComparacion { get => _encabezadoComparacion; set => SetProperty(ref _encabezadoComparacion, value); }

        // ── Indicadores ───────────────────────────────────────────────────────────

        public ObservableCollection<CarteraTarjeta> Tarjetas { get; } = new();

        private string _conteoSalud = string.Empty;
        public string ConteoSalud { get => _conteoSalud; set => SetProperty(ref _conteoSalud, value); }

        public string ReglaSalud => CarteraFormato.ReglaSalud;

        // ── Tabla y filtros ───────────────────────────────────────────────────────

        public ObservableCollection<CarteraFilaItem> Filas { get; } = new();

        private string _busqueda = string.Empty;
        public string Busqueda { get => _busqueda; set { if (SetProperty(ref _busqueda, value)) AplicarFiltros(); } }

        public IReadOnlyList<string> OpcionesSalud { get; } = new[] { "Salud: Todos", "Riesgo", "Atención", "Sano", "Sin saldo" };

        private int _filtroSalud;
        public int FiltroSalud { get => _filtroSalud; set { if (SetProperty(ref _filtroSalud, value)) AplicarFiltros(); } }

        private bool _soloConAdeudo = true;
        public bool SoloConAdeudo { get => _soloConAdeudo; set { if (SetProperty(ref _soloConAdeudo, value)) AplicarFiltros(); } }

        private bool _soloConElevadores;
        public bool SoloConElevadores { get => _soloConElevadores; set { if (SetProperty(ref _soloConElevadores, value)) AplicarFiltros(); } }

        private string _totales = string.Empty;
        public string Totales { get => _totales; set => SetProperty(ref _totales, value); }

        private bool _sinResultados;
        public bool SinResultados { get => _sinResultados; set => SetProperty(ref _sinResultados, value); }

        // ── Panel lateral ─────────────────────────────────────────────────────────

        private CarteraFilaItem? _seleccionada;
        public CarteraFilaItem? Seleccionada
        {
            get => _seleccionada;
            set
            {
                if (!SetProperty(ref _seleccionada, value)) return;
                OnPropertyChanged(nameof(HaySeleccion));
                _ = CargarDetalleAsync();
            }
        }
        public bool HaySeleccion => Seleccionada != null;

        public ObservableCollection<CarteraSegmento> Antiguedad { get; } = new();
        public ObservableCollection<CarteraFacturaPendienteDto> FacturasPendientes { get; } = new();
        public ObservableCollection<CarteraElevadorDto> ElevadoresCliente { get; } = new();
        public ObservableCollection<CarteraEvolucionDto> Evolucion { get; } = new();

        private bool _cargandoDetalle;
        public bool CargandoDetalle { get => _cargandoDetalle; set => SetProperty(ref _cargandoDetalle, value); }

        private string _ultimoPago = string.Empty;
        public string UltimoPago { get => _ultimoPago; set => SetProperty(ref _ultimoPago, value); }

        private string _tituloFacturas = "Facturas pendientes";
        public string TituloFacturas { get => _tituloFacturas; set => SetProperty(ref _tituloFacturas, value); }

        private string _tituloElevadores = "Elevadores";
        public string TituloElevadores { get => _tituloElevadores; set => SetProperty(ref _tituloElevadores, value); }

        // ── Carga ─────────────────────────────────────────────────────────────────

        public async Task InicializarAsync()
        {
            if (_inicializado) return;
            try
            {
                var entidades = await _entidadService.GetEntidadesAsync(new EntidadQueryDto { Estatus = true });
                Entidades.Clear();
                foreach (var e in entidades.OrderByDescending(e => e.EsPredeterminada).ThenBy(e => e.IdEntidad))
                    Entidades.Add(e);
                _entidad = Entidades.FirstOrDefault();
                OnPropertyChanged(nameof(Entidad));
            }
            catch (Exception ex)
            {
                Error = $"No se pudieron cargar las razones sociales: {ex.Message}";
                return;
            }

            _inicializado = true;
            await CargarAsync();
        }

        public async Task CargarAsync()
        {
            if (Entidad == null) return;
            var corte = (FechaCorte ?? DateTimeOffset.Now).Date;

            IsLoading = true;
            Error = null;
            try
            {
                _respuesta = await _service.ObtenerAsync(Entidad.IdEntidad, corte, ClaveComparar);

                Subtitulo = $"Al {_respuesta.FechaCorte:dd/MM/yyyy}" +
                    (_respuesta.FechaComparacion is DateTime fc ? $"  ·  comparado contra el {fc:dd/MM/yyyy}" : string.Empty);
                EncabezadoComparacion = Comparar switch { 0 => "vs. mes ant.", 1 => "vs. inicio año", _ => string.Empty };

                ArmarTarjetas(_respuesta.Actual, _respuesta.Anterior);
                var a = _respuesta.Actual;
                ConteoSalud = $"{a.ClientesRiesgo} en riesgo · {a.ClientesAtencion} en atención · {a.ClientesSanos} sanos";

                var claveSeleccionada = Seleccionada?.Fila.Clave;
                AplicarFiltros();
                Seleccionada = Filas.FirstOrDefault(f => f.Fila.Clave == claveSeleccionada);
            }
            catch (Exception ex)
            {
                Error = $"No se pudo cargar la cartera: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        private void ArmarTarjetas(CarteraIndicadoresDto a, CarteraIndicadoresDto? p)
        {
            Tarjetas.Clear();

            var detalleClientes = $"{a.ClientesConElevadores} con elevadores";
            if (a.ClientesFueraCatalogo > 0)
                detalleClientes += $" · {a.ClientesFueraCatalogo} deudores fuera del catálogo";
            Tarjetas.Add(new CarteraTarjeta("Clientes", a.Clientes.ToString("N0", CarteraFormato.Cultura), detalleClientes));

            var marcas = a.Marcas.Count == 0 ? "Sin elevadores registrados" : string.Join(", ", a.Marcas.Take(3).Select(m => $"{m.Marca} {m.Elevadores}"));
            Tarjetas.Add(new CarteraTarjeta("Elevadores", a.Elevadores.ToString("N0", CarteraFormato.Cultura), marcas));

            Tarjetas.Add(new CarteraTarjeta("Cartera por cobrar", CarteraFormato.Compacto(a.Cartera), null,
                p == null ? null : CarteraDelta.Porcentaje(a.Cartera, p.Cartera)));

            Tarjetas.Add(new CarteraTarjeta("% vencido", $"{a.PorcentajeVencido:0}%", $"{CarteraFormato.Compacto(a.Vencido)} vencido",
                p == null ? null : CarteraDelta.Cambio(a.PorcentajeVencido - p.PorcentajeVencido, "pts")));

            Tarjetas.Add(new CarteraTarjeta("Días promedio de cobro",
                a.DiasPromedioCobro is decimal d ? $"{d:0} días" : "—", "Facturas pagadas en 12 meses",
                p?.DiasPromedioCobro is decimal pd && a.DiasPromedioCobro is decimal ad ? CarteraDelta.Cambio(ad - pd, "días") : null));

            Tarjetas.Add(new CarteraTarjeta("Concentración", $"{a.Concentracion5:0}%", "de la cartera en los 5 que más deben",
                p == null ? null : CarteraDelta.Cambio(a.Concentracion5 - p.Concentracion5, "pts")));
        }

        private void AplicarFiltros()
        {
            if (_respuesta == null) return;

            var texto = Busqueda?.Trim() ?? string.Empty;
            var salud = FiltroSalud switch
            {
                1 => CarteraFormato.Riesgo,
                2 => CarteraFormato.Atencion,
                3 => CarteraFormato.Sano,
                4 => CarteraFormato.SinSaldo,
                _ => null
            };
            var hayComparacion = _respuesta.FechaComparacion.HasValue;

            var visibles = _respuesta.Clientes.Where(f =>
                    (texto.Length == 0
                        || f.Nombre.Contains(texto, StringComparison.CurrentCultureIgnoreCase)
                        || (f.Rfc?.Contains(texto, StringComparison.OrdinalIgnoreCase) ?? false))
                    && (salud == null || f.Salud == salud)
                    && (!SoloConAdeudo || f.Saldo > 0.005m)
                    && (!SoloConElevadores || f.Elevadores > 0))
                .ToList();

            var seleccion = Seleccionada?.Fila.Clave;
            Filas.Clear();
            foreach (var f in visibles)
                Filas.Add(new CarteraFilaItem(f, hayComparacion));

            var saldo = visibles.Sum(f => f.Saldo);
            var vencido = visibles.Sum(f => f.Vencido);
            Totales = $"{visibles.Count} clientes   ·   Saldo {CarteraFormato.Dinero(saldo)}   ·   Vencido {CarteraFormato.Dinero(vencido)}" +
                      (saldo > 0 ? $" ({vencido / saldo * 100m:0}%)" : string.Empty);
            SinResultados = visibles.Count == 0;

            var reseleccion = Filas.FirstOrDefault(f => f.Fila.Clave == seleccion);
            if (!ReferenceEquals(reseleccion, Seleccionada))
                Seleccionada = reseleccion;
        }

        private async Task CargarDetalleAsync()
        {
            var version = ++_versionDetalle;
            Antiguedad.Clear();
            FacturasPendientes.Clear();
            ElevadoresCliente.Clear();
            Evolucion.Clear();
            UltimoPago = string.Empty;

            var item = Seleccionada;
            if (item == null || Entidad == null || _respuesta == null) return;
            var f = item.Fila;

            foreach (var s in CarteraSegmento.Armar(f))
                Antiguedad.Add(s);
            UltimoPago = f.FechaUltimoPago is DateTime up
                ? $"{up:dd/MM/yyyy} — {CarteraFormato.Dinero(f.MontoUltimoPago ?? 0m)}"
                : "Sin pagos registrados";

            CargandoDetalle = true;
            try
            {
                var detalle = await _service.ObtenerDetalleAsync(Entidad.IdEntidad, f.Clave, f.IdCliente, _respuesta.FechaCorte);
                if (version != _versionDetalle) return;

                foreach (var fp in detalle.Facturas) FacturasPendientes.Add(fp);
                foreach (var e in detalle.Elevadores) ElevadoresCliente.Add(e);
                foreach (var ev in detalle.Evolucion) Evolucion.Add(ev);
                TituloFacturas = $"Facturas pendientes ({detalle.Facturas.Count})";
                TituloElevadores = f.EnCatalogo ? $"Elevadores ({detalle.Elevadores.Count})" : "Elevadores (no está en el catálogo de Clientes)";
            }
            catch (Exception ex)
            {
                if (version == _versionDetalle)
                    Error = $"No se pudo cargar el detalle del cliente: {ex.Message}";
            }
            finally
            {
                if (version == _versionDetalle)
                    CargandoDetalle = false;
            }
        }

        // ── Reportes ──────────────────────────────────────────────────────────────

        public Task<string> GenerarPdfAsync() => _exportService.GenerarPdfAsync(ArmarReporte());

        public Task<string> GenerarExcelAsync() => _exportService.GenerarExcelAsync(ArmarReporte());

        private CarteraClientesReporte ArmarReporte()
        {
            if (_respuesta == null || Entidad == null)
                throw new InvalidOperationException("Primero carga la cartera.");

            var filtros = new List<string>();
            if (FiltroSalud > 0) filtros.Add(OpcionesSalud[FiltroSalud]);
            if (SoloConAdeudo) filtros.Add("solo con adeudo");
            if (SoloConElevadores) filtros.Add("solo con elevadores");
            if (!string.IsNullOrWhiteSpace(Busqueda)) filtros.Add($"búsqueda \"{Busqueda.Trim()}\"");

            return new CarteraClientesReporte
            {
                RazonSocial = string.IsNullOrWhiteSpace(Entidad.RazonSocial) ? Entidad.NombreComercial ?? string.Empty : Entidad.RazonSocial,
                Rfc = Entidad.RFC,
                FechaCorte = _respuesta.FechaCorte,
                FechaComparacion = _respuesta.FechaComparacion,
                FiltrosTexto = filtros.Count == 0 ? null : "Filtros: " + string.Join(", ", filtros),
                Actual = _respuesta.Actual,
                Anterior = _respuesta.Anterior,
                Filas = Filas.Select(f => f.Fila).ToList()
            };
        }
    }

    // ── Elementos de la vista ─────────────────────────────────────────────────────

    public static class CarteraColores
    {
        public static readonly SolidColorBrush Riesgo = new(Color.FromArgb(255, 0xD1, 0x34, 0x38));
        public static readonly SolidColorBrush Atencion = new(Color.FromArgb(255, 0xF2, 0xA9, 0x00));
        public static readonly SolidColorBrush Sano = new(Color.FromArgb(255, 0x10, 0x89, 0x3E));
        public static readonly SolidColorBrush Neutro = new(Color.FromArgb(255, 0xA0, 0xA0, 0xA0));
        public static readonly SolidColorBrush PorVencer = new(Color.FromArgb(255, 0x6B, 0x8E, 0xB8));
        public static readonly SolidColorBrush Naranja = new(Color.FromArgb(255, 0xE8, 0x6A, 0x1C));

        public static SolidColorBrush DeSalud(string? salud) => salud switch
        {
            CarteraFormato.Riesgo => Riesgo,
            CarteraFormato.Atencion => Atencion,
            CarteraFormato.Sano => Sano,
            _ => Neutro
        };
    }

    /// <summary>Cambio contra la fecha de comparación. En deuda, subir es malo (rojo) y bajar es bueno (verde).</summary>
    public sealed class CarteraDelta
    {
        public string Texto { get; }
        public SolidColorBrush Color { get; }

        private CarteraDelta(string texto, SolidColorBrush color) { Texto = texto; Color = color; }

        public static CarteraDelta Cambio(decimal cambio, string unidad) =>
            Math.Abs(cambio) < 0.5m
                ? new CarteraDelta("= sin cambio", CarteraColores.Neutro)
                : new CarteraDelta($"{(cambio > 0 ? "▲" : "▼")} {Math.Abs(cambio):0} {unidad}", cambio > 0 ? CarteraColores.Riesgo : CarteraColores.Sano);

        public static CarteraDelta Porcentaje(decimal actual, decimal anterior) =>
            anterior == 0
                ? (actual == 0 ? new CarteraDelta("= sin cambio", CarteraColores.Neutro) : new CarteraDelta("▲ nuevo", CarteraColores.Riesgo))
                : Cambio((actual - anterior) / anterior * 100m, "%");

        public static CarteraDelta Monto(decimal cambio) =>
            Math.Abs(cambio) < 1m
                ? new CarteraDelta("=", CarteraColores.Neutro)
                : new CarteraDelta($"{(cambio > 0 ? "▲" : "▼")} {CarteraFormato.Compacto(Math.Abs(cambio))}", cambio > 0 ? CarteraColores.Riesgo : CarteraColores.Sano);
    }

    public sealed class CarteraTarjeta
    {
        public CarteraTarjeta(string titulo, string valor, string? detalle, CarteraDelta? delta = null)
        {
            Titulo = titulo;
            Valor = valor;
            Detalle = detalle ?? string.Empty;
            DeltaTexto = delta?.Texto ?? string.Empty;
            DeltaColor = delta?.Color ?? CarteraColores.Neutro;
        }

        public string Titulo { get; }
        public string Valor { get; }
        public string Detalle { get; }
        public string DeltaTexto { get; }
        public SolidColorBrush DeltaColor { get; }
        public Visibility DetalleVisible => string.IsNullOrEmpty(Detalle) ? Visibility.Collapsed : Visibility.Visible;
        public Visibility DeltaVisible => string.IsNullOrEmpty(DeltaTexto) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Renglón de la tabla. Los clientes sin elevadores se atenúan, pero su semáforo conserva el color.</summary>
    public sealed class CarteraFilaItem
    {
        public CarteraFilaItem(CarteraClienteFilaDto fila, bool hayComparacion)
        {
            Fila = fila;
            var delta = hayComparacion ? CarteraDelta.Monto(fila.Vencido - (fila.VencidoAnterior ?? 0m)) : null;
            DeltaTexto = delta?.Texto ?? string.Empty;
            DeltaColor = delta?.Color ?? CarteraColores.Neutro;
        }

        public CarteraClienteFilaDto Fila { get; }

        public SolidColorBrush SaludColor => CarteraColores.DeSalud(Fila.Salud);
        public string SaludTexto => CarteraFormato.TextoSalud(Fila.Salud);
        public double OpacidadTexto => Fila.Elevadores == 0 ? 0.45 : 1.0;
        public string Nombre => Fila.Nombre;
        public string NotaCliente => Fila.EnCatalogo ? (Fila.Rfc ?? string.Empty) : $"{Fila.Rfc} · no está en Clientes";
        public string Elevadores => Fila.Elevadores.ToString(CarteraFormato.Cultura);
        public string DiasCreditoTexto => Fila.DiasCredito is int dc ? $"Días de crédito: {dc}" : "Días de crédito: sin dato";
        public string Marcas => string.IsNullOrWhiteSpace(Fila.Marcas) ? "—" : Fila.Marcas!;
        public string Facturado12m => CarteraFormato.Compacto(Fila.Facturado12m);
        public string Saldo => CarteraFormato.Compacto(Fila.Saldo);
        public string Vencido => CarteraFormato.Compacto(Fila.Vencido);
        public string Antiguedad => Fila.AntiguedadMax is int d ? $"{d} d" : "—";
        public string DiasPago => Fila.DiasPago is decimal d ? d.ToString("0", CarteraFormato.Cultura) : "—";
        public string DeltaTexto { get; }
        public SolidColorBrush DeltaColor { get; }
        public Visibility EmpeoroVisible => Fila.Empeoro ? Visibility.Visible : Visibility.Collapsed;
        public string Tooltip =>
            $"{Fila.Nombre}\nSaldo {CarteraFormato.Dinero(Fila.Saldo)} · Vencido {CarteraFormato.Dinero(Fila.Vencido)}" +
            $"\nFacturado 12 m {CarteraFormato.Dinero(Fila.Facturado12m)}" +
            (Fila.Elevadores == 0 ? "\nSin elevadores registrados" : string.Empty);
    }

    /// <summary>Un tramo de la antigüedad del saldo (barra apilada + cifra).</summary>
    public sealed class CarteraSegmento
    {
        public const double AnchoBarra = 330;

        public string Etiqueta { get; init; } = string.Empty;
        public string Monto { get; init; } = string.Empty;
        public string Porcentaje { get; init; } = string.Empty;
        public double Ancho { get; init; }
        public SolidColorBrush Color { get; init; } = CarteraColores.Neutro;

        public static IEnumerable<CarteraSegmento> Armar(CarteraClienteFilaDto f)
        {
            var tramos = new (string Etiqueta, decimal Monto, SolidColorBrush Color)[]
            {
                ("Por vencer", f.PorVencer, CarteraColores.PorVencer),
                ("1-30", f.Vencido1a30, CarteraColores.Atencion),
                ("31-60", f.Vencido31a60, CarteraColores.Naranja),
                ("61-90", f.Vencido61a90, CarteraColores.Riesgo),
                ("Más de 90", f.VencidoMas90, new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x8E, 0x1B, 0x1E)))
            };
            var total = tramos.Sum(t => t.Monto);
            foreach (var t in tramos)
            {
                var proporcion = total > 0 ? (double)(t.Monto / total) : 0d;
                yield return new CarteraSegmento
                {
                    Etiqueta = t.Etiqueta,
                    Monto = CarteraFormato.Compacto(t.Monto),
                    Porcentaje = total > 0 ? $"{proporcion * 100:0}%" : "—",
                    Ancho = Math.Round(proporcion * AnchoBarra, 1),
                    Color = t.Color
                };
            }
        }
    }
}
