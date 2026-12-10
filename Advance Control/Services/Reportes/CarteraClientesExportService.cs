using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using Advance_Control.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Advance_Control.Services.Reportes
{
    /// <summary>Lo que se imprime o exporta: la entidad, el periodo, los indicadores y los renglones ya filtrados.</summary>
    public sealed class CarteraClientesReporte
    {
        public string RazonSocial { get; init; } = string.Empty;
        public string? Rfc { get; init; }
        public DateTime FechaCorte { get; init; }
        public DateTime? FechaComparacion { get; init; }
        public string? FiltrosTexto { get; init; }
        public CarteraIndicadoresDto Actual { get; init; } = new();
        public CarteraIndicadoresDto? Anterior { get; init; }
        public IReadOnlyList<CarteraClienteFilaDto> Filas { get; init; } = Array.Empty<CarteraClienteFilaDto>();
    }

    public interface ICarteraClientesExportService
    {
        Task<string> GenerarPdfAsync(CarteraClientesReporte reporte);
        Task<string> GenerarExcelAsync(CarteraClientesReporte reporte);
    }

    /// <summary>
    /// Reporte para imprimir (PDF carta horizontal, sin depender del color: el semáforo va en texto)
    /// y exportación a Excel (.xlsx escrito a mano: montos como números, dos hojas).
    /// </summary>
    public class CarteraClientesExportService : ICarteraClientesExportService
    {
        private static readonly CultureInfo Cultura = CarteraFormato.Cultura;

        public CarteraClientesExportService()
        {
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public Task<string> GenerarPdfAsync(CarteraClientesReporte reporte)
        {
            ArgumentNullException.ThrowIfNull(reporte);
            if (reporte.Filas.Count == 0)
                throw new InvalidOperationException("No hay clientes visibles para el reporte.");

            var ruta = RutaArchivo(reporte, "pdf");
            var a = reporte.Actual;
            var hayComparacion = reporte.FechaComparacion.HasValue && reporte.Anterior != null;

            Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(1.2f, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontSize(8.5f).FontFamily("Segoe UI"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Cartera de clientes").FontSize(16).SemiBold();
                            c.Item().Text($"{reporte.RazonSocial}{(string.IsNullOrWhiteSpace(reporte.Rfc) ? "" : $" ({reporte.Rfc})")}").FontSize(10);
                        });
                        row.ConstantItem(220).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text($"Al {reporte.FechaCorte:dd/MM/yyyy}").FontSize(10).SemiBold();
                            if (hayComparacion)
                                c.Item().AlignRight().Text($"Comparado contra el {reporte.FechaComparacion:dd/MM/yyyy}").FontColor(Colors.Grey.Darken1);
                            if (!string.IsNullOrWhiteSpace(reporte.FiltrosTexto))
                                c.Item().AlignRight().Text(reporte.FiltrosTexto).FontColor(Colors.Grey.Darken1);
                        });
                    });
                });

                page.Content().Column(contenido =>
                {
                    // Indicadores (solo en la primera página)
                    contenido.Item().PaddingTop(8).Row(row =>
                    {
                        void Tarjeta(string titulo, string valor, string? detalle)
                        {
                            row.RelativeItem().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(5).Column(c =>
                            {
                                c.Item().Text(titulo).FontColor(Colors.Grey.Darken2);
                                c.Item().Text(valor).FontSize(13).SemiBold();
                                if (!string.IsNullOrWhiteSpace(detalle))
                                    c.Item().Text(detalle).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                            });
                        }

                        var p = reporte.Anterior;
                        Tarjeta("Clientes", a.Clientes.ToString(Cultura), $"{a.ClientesConElevadores} con elevadores");
                        row.ConstantItem(4);
                        Tarjeta("Elevadores", a.Elevadores.ToString(Cultura), TopMarcas(a));
                        row.ConstantItem(4);
                        Tarjeta("Cartera por cobrar", CarteraFormato.Compacto(a.Cartera), hayComparacion ? DeltaPorcentaje(a.Cartera, p!.Cartera) : null);
                        row.ConstantItem(4);
                        Tarjeta("% vencido", $"{a.PorcentajeVencido:0}%", hayComparacion ? DeltaPuntos(a.PorcentajeVencido, p!.PorcentajeVencido) : null);
                        row.ConstantItem(4);
                        Tarjeta("Días promedio de cobro", a.DiasPromedioCobro is decimal d ? $"{d:0} días" : "—",
                            hayComparacion && a.DiasPromedioCobro.HasValue && p!.DiasPromedioCobro.HasValue ? DeltaDias(a.DiasPromedioCobro.Value, p.DiasPromedioCobro.Value) : null);
                        row.ConstantItem(4);
                        Tarjeta("Concentración", $"{a.Concentracion5:0}%", "Top 5 clientes");
                    });

                    contenido.Item().PaddingTop(8).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(52);   // Salud
                        c.RelativeColumn(3.2f); // Cliente
                        c.ConstantColumn(34);   // Elev.
                        c.RelativeColumn(1.4f); // Marcas
                        c.ConstantColumn(74);   // Fact 12m
                        c.ConstantColumn(62);   // Saldo
                        c.ConstantColumn(62);   // Vencido
                        c.ConstantColumn(42);   // Antig.
                        c.ConstantColumn(38);   // Días pago
                        if (hayComparacion) c.ConstantColumn(70); // vs anterior
                    });

                    table.Header(h =>
                    {
                        IContainer Celda(IContainer x) => x.BorderBottom(1).BorderColor(Colors.Grey.Darken1).PaddingVertical(3).PaddingHorizontal(2);
                        h.Cell().Element(Celda).Text("Salud").SemiBold();
                        h.Cell().Element(Celda).Text("Cliente").SemiBold();
                        h.Cell().Element(Celda).AlignRight().Text("Elev.").SemiBold();
                        h.Cell().Element(Celda).Text("Marcas").SemiBold();
                        h.Cell().Element(Celda).AlignRight().Text("Facturado 12 m").SemiBold();
                        h.Cell().Element(Celda).AlignRight().Text("Saldo").SemiBold();
                        h.Cell().Element(Celda).AlignRight().Text("Vencido").SemiBold();
                        h.Cell().Element(Celda).AlignRight().Text("Antig. máx.").SemiBold();
                        h.Cell().Element(Celda).AlignRight().Text("Días pago").SemiBold();
                        if (hayComparacion) h.Cell().Element(Celda).AlignRight().Text("Vencido vs. ant.").SemiBold();
                    });

                    foreach (var f in reporte.Filas)
                    {
                        var gris = f.Elevadores == 0;
                        IContainer Celda(IContainer x) => x.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2.5f).PaddingHorizontal(2);
                        void Texto(IContainer x, string texto, bool derecha = false, bool negrita = false)
                        {
                            var t = (derecha ? x.AlignRight() : x).Text(texto);
                            if (gris) t.FontColor(Colors.Grey.Darken1).Italic();
                            if (negrita) t.SemiBold();
                        }

                        Texto(table.Cell().Element(Celda), CarteraFormato.TextoSalud(f.Salud).ToUpper(Cultura), negrita: f.Salud == CarteraFormato.Riesgo);
                        Texto(table.Cell().Element(Celda), f.Nombre + (f.EnCatalogo ? "" : " (no está en Clientes)") + (gris ? " *" : ""));
                        Texto(table.Cell().Element(Celda), f.Elevadores.ToString(Cultura), true);
                        Texto(table.Cell().Element(Celda), f.Marcas ?? "—");
                        Texto(table.Cell().Element(Celda), CarteraFormato.Dinero(f.Facturado12m), true);
                        Texto(table.Cell().Element(Celda), CarteraFormato.Dinero(f.Saldo), true);
                        Texto(table.Cell().Element(Celda), CarteraFormato.Dinero(f.Vencido), true, f.Vencido > 0);
                        Texto(table.Cell().Element(Celda), f.AntiguedadMax is int d ? $"{d} d" : "—", true);
                        Texto(table.Cell().Element(Celda), f.DiasPago is decimal dp ? dp.ToString("0", Cultura) : "—", true);
                        if (hayComparacion)
                            Texto(table.Cell().Element(Celda), DeltaFila(f) + (f.Empeoro ? " EMPEORÓ" : ""), true, f.Empeoro);
                    }

                    var totalSaldo = reporte.Filas.Sum(f => f.Saldo);
                    var totalVencido = reporte.Filas.Sum(f => f.Vencido);
                    IContainer Total(IContainer x) => x.BorderTop(1).BorderColor(Colors.Grey.Darken1).PaddingVertical(3).PaddingHorizontal(2);
                    table.Cell().ColumnSpan(5).Element(Total).Text($"Totales: {reporte.Filas.Count} clientes").SemiBold();
                    table.Cell().Element(Total).AlignRight().Text(CarteraFormato.Dinero(totalSaldo)).SemiBold();
                    table.Cell().Element(Total).AlignRight().Text(CarteraFormato.Dinero(totalVencido)).SemiBold();
                    table.Cell().ColumnSpan(hayComparacion ? 3u : 2u).Element(Total).AlignRight()
                        .Text(totalSaldo > 0 ? $"{totalVencido / totalSaldo * 100m:0}% vencido" : "");
                    });
                });

                page.Footer().Column(c =>
                {
                    c.Item().Text("* Cliente sin elevadores registrados. Salud: RIESGO = algo vencido de más de 60 días o más de la mitad del saldo vencido; " +
                                  "ATENCIÓN = vencido de más de 30 días o al menos 25% del saldo; SANO = lo demás con saldo.")
                        .FontSize(7).FontColor(Colors.Grey.Darken1);
                    c.Item().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                        t.Span("Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });
            })).GeneratePdf(ruta);

            return Task.FromResult(ruta);
        }

        public Task<string> GenerarExcelAsync(CarteraClientesReporte reporte)
        {
            ArgumentNullException.ThrowIfNull(reporte);
            if (reporte.Filas.Count == 0)
                throw new InvalidOperationException("No hay clientes visibles para exportar.");

            var hayComparacion = reporte.FechaComparacion.HasValue;
            var cartera = new List<object?[]>
            {
                new object?[] { "Cartera de clientes", reporte.RazonSocial, $"Al {reporte.FechaCorte:dd/MM/yyyy}",
                    hayComparacion ? $"Comparado contra el {reporte.FechaComparacion:dd/MM/yyyy}" : null },
                Array.Empty<object?>()
            };
            var encabezado = new List<object?> { "Salud", "Cliente", "RFC", "En catálogo", "Días de crédito", "Elevadores", "Marcas",
                "Facturado 12 m", "Saldo", "Vencido", "% vencido", "Facturas pendientes", "Antigüedad máx. (días)", "Días de pago", "Último pago", "Monto último pago" };
            if (hayComparacion)
                encabezado.AddRange(new object?[] { "Saldo anterior", "Vencido anterior", "Cambio en vencido", "Salud anterior", "Empeoró" });
            cartera.Add(encabezado.ToArray());

            foreach (var f in reporte.Filas)
            {
                var fila = new List<object?>
                {
                    CarteraFormato.TextoSalud(f.Salud), f.Nombre, f.Rfc, f.EnCatalogo ? "Sí" : "No", f.DiasCredito, f.Elevadores, f.Marcas,
                    f.Facturado12m, f.Saldo, f.Vencido, f.Saldo > 0 ? Math.Round(f.Vencido / f.Saldo * 100m, 1) : 0m,
                    f.FacturasPendientes, f.AntiguedadMax, f.DiasPago, f.FechaUltimoPago?.ToString("dd/MM/yyyy"), f.MontoUltimoPago
                };
                if (hayComparacion)
                    fila.AddRange(new object?[] { f.SaldoAnterior, f.VencidoAnterior, f.Vencido - (f.VencidoAnterior ?? 0m),
                        CarteraFormato.TextoSalud(f.SaludAnterior), f.Empeoro ? "Sí" : "No" });
                cartera.Add(fila.ToArray());
            }

            var antiguedad = new List<object?[]>
            {
                new object?[] { "Cliente", "RFC", "Saldo", "Por vencer", "Vencido 1-30", "Vencido 31-60", "Vencido 61-90", "Vencido más de 90" }
            };
            antiguedad.AddRange(reporte.Filas.Where(f => f.Saldo > 0).Select(f => new object?[]
                { f.Nombre, f.Rfc, f.Saldo, f.PorVencer, f.Vencido1a30, f.Vencido31a60, f.Vencido61a90, f.VencidoMas90 }));

            var ruta = RutaArchivo(reporte, "xlsx");
            XlsxSencillo.Escribir(ruta, new[] { ("Cartera", cartera, 2), ("Antigüedad", antiguedad, 0) });
            return Task.FromResult(ruta);
        }

        private static string TopMarcas(CarteraIndicadoresDto a) =>
            a.Marcas.Count == 0 ? "Sin marcas registradas" : string.Join(", ", a.Marcas.Take(3).Select(m => $"{m.Marca} {m.Elevadores}"));

        private static string DeltaPorcentaje(decimal actual, decimal anterior)
        {
            if (anterior == 0) return actual == 0 ? "= sin cambio" : "nuevo";
            var cambio = (actual - anterior) / anterior * 100m;
            return Math.Abs(cambio) < 0.5m ? "= sin cambio" : $"{(cambio > 0 ? "▲" : "▼")} {Math.Abs(cambio):0}% vs. anterior";
        }

        private static string DeltaPuntos(decimal actual, decimal anterior)
        {
            var cambio = actual - anterior;
            return Math.Abs(cambio) < 0.5m ? "= sin cambio" : $"{(cambio > 0 ? "▲" : "▼")} {Math.Abs(cambio):0} pts vs. anterior";
        }

        private static string DeltaDias(decimal actual, decimal anterior)
        {
            var cambio = actual - anterior;
            return Math.Abs(cambio) < 0.5m ? "= sin cambio" : $"{(cambio > 0 ? "▲" : "▼")} {Math.Abs(cambio):0} días vs. anterior";
        }

        private static string DeltaFila(CarteraClienteFilaDto f)
        {
            var cambio = f.Vencido - (f.VencidoAnterior ?? 0m);
            return Math.Abs(cambio) < 1m ? "=" : $"{(cambio > 0 ? "▲" : "▼")} {CarteraFormato.Dinero(Math.Abs(cambio))}";
        }

        private static string RutaArchivo(CarteraClientesReporte reporte, string extension)
        {
            var carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                global::Advance_Control.Utilities.EntornoApp.CarpetaDocumentos, "Cartera de clientes");
            Directory.CreateDirectory(carpeta);
            var entidad = string.Concat((reporte.Rfc ?? reporte.RazonSocial).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
            return Path.Combine(carpeta, $"Cartera_{entidad}_{reporte.FechaCorte:yyyyMMdd}_{DateTime.Now:HHmmss}.{extension}");
        }
    }

    /// <summary>
    /// Escritor mínimo de .xlsx (Office Open XML) sin dependencias: texto como inlineStr, números
    /// como número, una fila de encabezado en negritas y columnas con ancho fijo.
    /// </summary>
    internal static class XlsxSencillo
    {
        /// <param name="hojas">Nombre, filas y el índice (base 0) de la fila de encabezado en negritas.</param>
        public static void Escribir(string ruta, IReadOnlyList<(string Nombre, List<object?[]> Filas, int FilaEncabezado)> hojas)
        {
            if (File.Exists(ruta)) File.Delete(ruta);
            using var zip = ZipFile.Open(ruta, ZipArchiveMode.Create);

            void Parte(string nombre, string contenido)
            {
                using var w = new StreamWriter(zip.CreateEntry(nombre, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(contenido);
            }

            var tipos = new StringBuilder(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (var i = 1; i <= hojas.Count; i++)
                tipos.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            tipos.Append("</Types>");
            Parte("[Content_Types].xml", tipos.ToString());

            Parte("_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>");

            var libro = new StringBuilder(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            var relaciones = new StringBuilder(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (var i = 1; i <= hojas.Count; i++)
            {
                libro.Append($"<sheet name=\"{SecurityElement.Escape(hojas[i - 1].Nombre)}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>");
                relaciones.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
            }
            relaciones.Append($"<Relationship Id=\"rId{hojas.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            libro.Append("</sheets></workbook>");
            relaciones.Append("</Relationships>");
            Parte("xl/workbook.xml", libro.ToString());
            Parte("xl/_rels/workbook.xml.rels", relaciones.ToString());

            // Estilos: 0 normal, 1 negritas, 2 número #,##0.00
            Parte("xl/styles.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
                "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
                "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                "<cellXfs count=\"3\">" +
                "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
                "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
                "<xf numFmtId=\"4\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
                "</cellXfs></styleSheet>");

            for (var i = 0; i < hojas.Count; i++)
            {
                var (_, filas, filaEncabezado) = hojas[i];
                var columnas = filas.Count == 0 ? 1 : Math.Max(1, filas.Max(f => f.Length));
                var hoja = new StringBuilder(
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
                hoja.Append($"<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"{filaEncabezado + 1}\" topLeftCell=\"A{filaEncabezado + 2}\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
                hoja.Append("<cols>");
                for (var c = 1; c <= columnas; c++)
                    hoja.Append($"<col min=\"{c}\" max=\"{c}\" width=\"{(c == 2 && i == 0 || c == 1 && i == 1 ? 42 : 16)}\" customWidth=\"1\"/>");
                hoja.Append("</cols><sheetData>");

                for (var r = 0; r < filas.Count; r++)
                {
                    hoja.Append($"<row r=\"{r + 1}\">");
                    var negrita = r == filaEncabezado || r == 0;
                    for (var c = 0; c < filas[r].Length; c++)
                    {
                        var valor = filas[r][c];
                        if (valor == null) continue;
                        var referencia = $"{Columna(c)}{r + 1}";
                        switch (valor)
                        {
                            case decimal d:
                                hoja.Append($"<c r=\"{referencia}\" s=\"2\"><v>{d.ToString(CultureInfo.InvariantCulture)}</v></c>");
                                break;
                            case int n:
                                hoja.Append($"<c r=\"{referencia}\"><v>{n.ToString(CultureInfo.InvariantCulture)}</v></c>");
                                break;
                            default:
                                hoja.Append($"<c r=\"{referencia}\" t=\"inlineStr\"{(negrita ? " s=\"1\"" : "")}><is><t>{SecurityElement.Escape(valor.ToString())}</t></is></c>");
                                break;
                        }
                    }
                    hoja.Append("</row>");
                }
                hoja.Append("</sheetData></worksheet>");
                Parte($"xl/worksheets/sheet{i + 1}.xml", hoja.ToString());
            }
        }

        private static string Columna(int indice)
        {
            var nombre = string.Empty;
            indice++;
            while (indice > 0)
            {
                var resto = (indice - 1) % 26;
                nombre = (char)('A' + resto) + nombre;
                indice = (indice - 1) / 26;
            }
            return nombre;
        }
    }
}
