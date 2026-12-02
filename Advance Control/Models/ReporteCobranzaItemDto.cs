using System;
using System.Globalization;
using System.Linq;

namespace Advance_Control.Models
{
    public class ReporteCobranzaItemDto
    {
        public int OrdenGrupo { get; set; }
        public string? Estado { get; set; }
        public int? IdFactura { get; set; }
        public string? Folio { get; set; }
        public DateTime FechaFactura { get; set; }
        public decimal Total { get; set; }
        public bool Pagada { get; set; }
        public int? IdOperacion { get; set; }
        public string? OperacionIdentificador { get; set; }
        public string? OperacionCliente { get; set; }
        public string? TecnicoAtiende { get; set; }
        public string? MovimientosTexto { get; set; }
        public DateTime? FechaVencimiento { get; set; }
        public int DiasVencido { get; set; }
        public string? BucketVencimiento { get; set; }
        /// <summary>Número visible de la operación ("R..." si es recuperada). Migración 142.</summary>
        public string? OperacionFolio { get; set; }
        /// <summary>Descripciones de los conceptos de la factura, en orden (null en operaciones sin factura). Migración 165.</summary>
        public string[]? Conceptos { get; set; }

        /// <summary>True cuando la fila es una operación finalizada que aún no tiene factura (grupo 2).</summary>
        public bool EsSinFacturar => OrdenGrupo == 2;

        /// <summary>Factura sin pagar cuya fecha de vencimiento ya pasó.</summary>
        public bool EsVencida => OrdenGrupo == 1 && FechaVencimiento.HasValue && FechaVencimiento.Value < DateTime.Now;

        /// <summary>Factura sin pagar que todavía no vence (su vencimiento no ha pasado o no tiene fecha de vencimiento).</summary>
        public bool EsPorVencer => OrdenGrupo == 1 && !EsVencida;

        /// <summary>Factura pagada (grupo 3).</summary>
        public bool EsPagada => OrdenGrupo == 3;

        public string FolioTexto => EsSinFacturar
            ? $"OP:{(string.IsNullOrWhiteSpace(OperacionFolio) ? IdOperacion?.ToString() : OperacionFolio)}"
            : string.IsNullOrWhiteSpace(Folio) ? "Sin folio" : Folio;
        public string FechaFacturaTexto => FechaFactura == default ? string.Empty : FechaFactura.ToString("dd/MM/yyyy");
        public string TotalTexto => Total.ToString("C2", new CultureInfo("es-MX"));
        public string PagadaTexto => Pagada ? "Pagada" : "Pendiente";
        public string EstadoTexto => Estado ?? PagadaTexto;
        public string OperacionTexto => IdOperacion.HasValue
            ? $"#{OperacionFolio ?? IdOperacion.ToString()} - {OperacionCliente ?? "Sin cliente"} ({OperacionIdentificador ?? "Sin equipo"})"
            : "Sin operación vinculada";
        /// <summary>
        /// Columna "Concepto" del reporte: la operación si la factura está vinculada a una; si no,
        /// su único concepto completo o, con varios, las primeras 10 palabras de cada uno separadas por "; ".
        /// </summary>
        public string ConceptoTexto
        {
            get
            {
                if (IdOperacion.HasValue) return OperacionTexto;

                var conceptos = (Conceptos ?? Array.Empty<string>())
                    .Select(c => string.Join(' ', (c ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
                    .Where(c => c.Length > 0)
                    .ToList();

                if (conceptos.Count == 0) return "Sin operación vinculada";
                if (conceptos.Count == 1) return conceptos[0];

                return string.Join("; ", conceptos.Select(c =>
                {
                    var palabras = c.Split(' ');
                    return palabras.Length <= 10 ? c : string.Join(' ', palabras.Take(10)) + "...";
                }));
            }
        }

        public string TecnicoTexto => string.IsNullOrWhiteSpace(TecnicoAtiende) ? "Sin técnico asignado" : TecnicoAtiende;
        public string MovimientosResumenTexto => EsSinFacturar
            ? "No aplica (sin factura)"
            : string.IsNullOrWhiteSpace(MovimientosTexto) ? "Sin movimientos" : MovimientosTexto;
        public string BucketVencimientoTexto => EsSinFacturar
            ? "No aplica (sin factura)"
            : string.IsNullOrWhiteSpace(BucketVencimiento) ? "Sin vencimiento" : BucketVencimiento!;
        public string DiasVencidoTexto => DiasVencido > 0 ? $"Vencida hace {DiasVencido} día(s)" : BucketVencimientoTexto;
    }
}
