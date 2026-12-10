using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Advance_Control.Models
{
    /// <summary>Respuesta de api/cartera-clientes (pantalla Cartera de clientes, Dirección).</summary>
    public class CarteraClientesRespuestaDto
    {
        public int IdEntidad { get; set; }
        public DateTime FechaCorte { get; set; }
        public DateTime? FechaComparacion { get; set; }
        public CarteraIndicadoresDto Actual { get; set; } = new();
        public CarteraIndicadoresDto? Anterior { get; set; }
        public List<CarteraClienteFilaDto> Clientes { get; set; } = new();
    }

    public class CarteraIndicadoresDto
    {
        public int Clientes { get; set; }
        public int ClientesConElevadores { get; set; }
        public int ClientesFueraCatalogo { get; set; }
        public int Elevadores { get; set; }
        public List<CarteraMarcaDto> Marcas { get; set; } = new();
        public decimal Cartera { get; set; }
        public decimal Vencido { get; set; }
        public decimal PorcentajeVencido { get; set; }
        public decimal? DiasPromedioCobro { get; set; }
        public decimal Concentracion5 { get; set; }
        public int ClientesRiesgo { get; set; }
        public int ClientesAtencion { get; set; }
        public int ClientesSanos { get; set; }
    }

    public class CarteraMarcaDto
    {
        public string Marca { get; set; } = string.Empty;
        public int Elevadores { get; set; }
    }

    public class CarteraClienteFilaDto
    {
        public string Clave { get; set; } = string.Empty;
        public int? IdCliente { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Rfc { get; set; }
        public bool EnCatalogo { get; set; }
        public int? DiasCredito { get; set; }
        public int Elevadores { get; set; }
        public string? Marcas { get; set; }
        public decimal Facturado12m { get; set; }
        public decimal Saldo { get; set; }
        public decimal Vencido { get; set; }
        public int FacturasPendientes { get; set; }
        public int? AntiguedadMax { get; set; }
        public decimal PorVencer { get; set; }
        public decimal Vencido1a30 { get; set; }
        public decimal Vencido31a60 { get; set; }
        public decimal Vencido61a90 { get; set; }
        public decimal VencidoMas90 { get; set; }
        public decimal? DiasPago { get; set; }
        public DateTime? FechaUltimoPago { get; set; }
        public decimal? MontoUltimoPago { get; set; }
        public string Salud { get; set; } = CarteraFormato.SinSaldo;
        public decimal? SaldoAnterior { get; set; }
        public decimal? VencidoAnterior { get; set; }
        public string? SaludAnterior { get; set; }
        public bool Empeoro { get; set; }
    }

    public class CarteraClienteDetalleDto
    {
        public List<CarteraFacturaPendienteDto> Facturas { get; set; } = new();
        public List<CarteraElevadorDto> Elevadores { get; set; } = new();
        public List<CarteraEvolucionDto> Evolucion { get; set; } = new();
    }

    public class CarteraFacturaPendienteDto
    {
        public int IdFactura { get; set; }
        public string? Serie { get; set; }
        public string? Folio { get; set; }
        public DateTime Fecha { get; set; }
        public DateTime? FechaVencimiento { get; set; }
        public decimal Total { get; set; }
        public decimal Saldo { get; set; }
        public int DiasVencida { get; set; }

        public string FolioTexto => $"{Serie}{Folio}";
        public string FechaTexto => Fecha.ToString("dd/MM/yyyy");
        public string TotalTexto => CarteraFormato.Dinero(Total);
        public string SaldoTexto => CarteraFormato.Dinero(Saldo);
        public string DiasTexto => DiasVencida > 0 ? $"{DiasVencida} d" : "Por vencer";
        public bool Vencida => DiasVencida > 0;
    }

    public class CarteraElevadorDto
    {
        public int IdEquipo { get; set; }
        public string? Identificador { get; set; }
        public string? Marca { get; set; }
        public string? Descripcion { get; set; }

        public string Texto => string.Join(" · ", new[] { Identificador, Marca, Descripcion }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    public class CarteraEvolucionDto
    {
        public DateTime Fecha { get; set; }
        public decimal Saldo { get; set; }
        public decimal Vencido { get; set; }

        public string MesTexto => CarteraFormato.Cultura.TextInfo.ToTitleCase(Fecha.ToString("MMM yy", CarteraFormato.Cultura).Replace(".", ""));
        public string VencidoTexto => CarteraFormato.Compacto(Vencido);
    }

    /// <summary>Formatos y textos compartidos por la pantalla, el PDF y el Excel.</summary>
    public static class CarteraFormato
    {
        public const string Riesgo = "riesgo";
        public const string Atencion = "atencion";
        public const string Sano = "sano";
        public const string SinSaldo = "sin_saldo";

        public static readonly CultureInfo Cultura = new("es-MX");

        public static string Dinero(decimal valor) => valor.ToString("$#,##0", Cultura);

        /// <summary>$10.0 M, $428 K, $950.</summary>
        public static string Compacto(decimal valor)
        {
            var abs = Math.Abs(valor);
            var signo = valor < 0 ? "-" : string.Empty;
            if (abs >= 1_000_000m) return $"{signo}${(abs / 1_000_000m).ToString("0.0", Cultura)} M";
            if (abs >= 1_000m) return $"{signo}${(abs / 1_000m).ToString("0", Cultura)} K";
            return $"{signo}${abs.ToString("0", Cultura)}";
        }

        public static string TextoSalud(string? salud) => salud switch
        {
            Riesgo => "Riesgo",
            Atencion => "Atención",
            Sano => "Sano",
            _ => "Sin saldo"
        };

        public const string ReglaSalud =
            "Riesgo: algo vencido de más de 60 días o más de la mitad del saldo vencido.\n" +
            "Atención: algo vencido de más de 30 días o al menos 25% del saldo vencido.\n" +
            "Sano: nada vencido de más de 30 días y menos de 25% vencido.\n" +
            "Sin saldo: no debe nada.";
    }
}
