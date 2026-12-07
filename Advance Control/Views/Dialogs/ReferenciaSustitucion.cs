using System;
using System.Linq;
using System.Threading.Tasks;
using Advance_Control.Models;
using Advance_Control.Services.Facturas;
using Advance_Control.Utilities;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Advance_Control.Views.Dialogs
{
    /// <summary>
    /// Botón "Referenciar" de las ventanas de timbrado: elige una factura CANCELADA (buscador por
    /// serie + folio) a la que el CFDI nuevo sustituye. La API agrega al XML el nodo CfdiRelacionados
    /// con TipoRelacion "04" (Sustitución de los CFDI previos) y el UUID de la cancelada.
    /// </summary>
    public sealed class ReferenciaSustitucion
    {
        private readonly Button _boton;
        private readonly Func<XamlRoot?> _xamlRoot;
        private readonly Func<string?> _rfcReceptor;

        /// <summary>Factura cancelada elegida, o null si el CFDI no sustituye a ninguna.</summary>
        public FacturaResumenDto? Factura { get; private set; }

        /// <summary>Para <see cref="CfdiTimbrarRequestDto.IdFacturaSustituida"/>.</summary>
        public int? IdFactura => Factura?.IdFactura;

        public ReferenciaSustitucion(Button boton, Func<XamlRoot?> xamlRoot, Func<string?> rfcReceptor)
        {
            _boton = boton;
            _xamlRoot = xamlRoot;
            _rfcReceptor = rfcReceptor;
            _boton.Click += async (_, _) => await AlPulsarAsync();
            Actualizar();
        }

        private async Task AlPulsarAsync()
        {
            var root = _xamlRoot();
            if (root == null) return;

            if (Factura != null)
            {
                var dialogo = new ContentDialog
                {
                    Title = $"Sustituye a la factura {Factura.FolioTitulo}",
                    Content = $"El CFDI nuevo irá relacionado (tipo 04, sustitución) con la factura cancelada {Factura.FolioTitulo}.\nUUID: {Factura.Uuid}",
                    PrimaryButtonText = "Cambiar",
                    SecondaryButtonText = "Quitar referencia",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = root
                };
                var r = await dialogo.ShowAsync();
                if (r == ContentDialogResult.Secondary) { Factura = null; Actualizar(); return; }
                if (r != ContentDialogResult.Primary) return;
            }

            await ElegirAsync(root);
        }

        private async Task ElegirAsync(XamlRoot root)
        {
            _boton.IsEnabled = false;
            System.Collections.Generic.List<FacturaResumenDto> canceladas;
            try
            {
                var facturas = await AppServices.Get<IFacturaService>().ObtenerFacturasAsync();
                var rfc = _rfcReceptor()?.Trim();
                canceladas = facturas
                    .Where(f => f.Cancelada && !f.EsComplementoPago && !string.IsNullOrWhiteSpace(f.Uuid))
                    // Primero las del mismo receptor, luego las más recientes.
                    .OrderByDescending(f => !string.IsNullOrEmpty(rfc) && string.Equals(f.ReceptorRfc?.Trim(), rfc, StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(f => f.Fecha)
                    .ToList();
            }
            catch (Exception ex)
            {
                await new ContentDialog { Title = "Error", Content = $"No se pudieron cargar las facturas: {ex.Message}", CloseButtonText = "Aceptar", XamlRoot = root }.ShowAsync();
                return;
            }
            finally
            {
                _boton.IsEnabled = true;
            }

            var elegido = await BuscadorListaDialog.ElegirAsync(root, "Referenciar factura cancelada", "Buscar por serie y folio (ej. A5)",
                "No hay facturas canceladas.",
                canceladas.Select(f => new BuscadorListaItem(f, Titulo(f), Subtitulo(f),
                    $"{f.FolioTitulo} {f.Serie} {f.Folio} {f.ReceptorNombre} {f.ReceptorRfc}")));
            if (elegido is not FacturaResumenDto factura) return;

            Factura = factura;
            Actualizar();
        }

        private static string Titulo(FacturaResumenDto f) =>
            $"{f.FolioTitulo} · {f.TotalTexto} · {f.EstadoCancelacionTexto}";

        private static string Subtitulo(FacturaResumenDto f)
        {
            var texto = $"{f.ReceptorNombre ?? "Sin receptor"} ({f.ReceptorRfc}) · emitida {f.Fecha:dd/MM/yyyy} por {f.EmisorRfc}";
            if (!string.IsNullOrWhiteSpace(f.UuidSustitucion))
                texto += " · ya tiene una factura que la sustituye";
            return texto;
        }

        private void Actualizar()
        {
            _boton.Content = Factura == null ? "Referenciar" : $"Sustituye a {Factura.FolioTitulo}";
            ToolTipService.SetToolTip(_boton, Factura == null
                ? "Relacionar este CFDI con una factura cancelada a la que sustituye (tipo de relación 04)"
                : $"Relacionado con la factura cancelada {Factura.FolioTitulo} ({Factura.Uuid}). Clic para cambiar o quitar.");
        }
    }
}
