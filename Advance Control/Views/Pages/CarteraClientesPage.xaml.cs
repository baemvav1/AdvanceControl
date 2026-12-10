using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Advance_Control.Utilities;
using Advance_Control.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Advance_Control.Views.Pages
{
    /// <summary>Cartera de clientes (Dirección): tablero de decisiones de cobranza por razón social.</summary>
    public sealed partial class CarteraClientesPage : Page
    {
        public CarteraClientesViewModel ViewModel { get; }

        public CarteraClientesPage()
        {
            ViewModel = AppServices.Get<CarteraClientesViewModel>();
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            await ViewModel.InicializarAsync();
        }

        private async void Actualizar_Click(object sender, RoutedEventArgs e) => await ViewModel.CargarAsync();

        private async void Imprimir_Click(object sender, RoutedEventArgs e) => await GenerarYAbrirAsync(sender, ViewModel.GenerarPdfAsync, "el reporte");

        private async void Excel_Click(object sender, RoutedEventArgs e) => await GenerarYAbrirAsync(sender, ViewModel.GenerarExcelAsync, "el Excel");

        private async Task GenerarYAbrirAsync(object sender, Func<Task<string>> generar, string que)
        {
            var boton = sender as Button;
            if (boton != null) boton.IsEnabled = false;
            try
            {
                var ruta = await generar();
                Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                await new ContentDialog
                {
                    Title = $"No se pudo generar {que}",
                    Content = ex.Message,
                    CloseButtonText = "Aceptar",
                    XamlRoot = XamlRoot
                }.ShowAsync();
            }
            finally
            {
                if (boton != null) boton.IsEnabled = true;
            }
        }
    }
}
