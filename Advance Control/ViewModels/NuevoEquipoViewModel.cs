using System;
using Advance_Control.Models;
using Advance_Control.Services.Logging;

namespace Advance_Control.ViewModels
{
    /// <summary>
    /// ViewModel para el formulario de nuevo equipo (también reutilizado para editar
    /// uno existente, ver <see cref="CargarDesde"/>).
    /// Gestiona los datos del equipo y la validación del formulario.
    /// </summary>
    public class NuevoEquipoViewModel : ViewModelBase
    {
        private readonly ILoggingService _logger;

        private int? _idEquipoEditando;
        /// <summary>
        /// Id del equipo que se está editando. Null cuando el formulario está en
        /// modo de creación (comportamiento por defecto).
        /// </summary>
        public int? IdEquipoEditando
        {
            get => _idEquipoEditando;
            set
            {
                if (SetProperty(ref _idEquipoEditando, value))
                    OnPropertyChanged(nameof(IsEditMode));
            }
        }

        /// <summary>
        /// True cuando el formulario está editando un equipo existente en vez de crear uno nuevo.
        /// </summary>
        public bool IsEditMode => IdEquipoEditando.HasValue;

        private string _marca = string.Empty;
        private string _creadoText = string.Empty;
        private string _paradasText = string.Empty;
        private string _kilogramosText = string.Empty;
        private string _personasText = string.Empty;
        private string _descripcion = string.Empty;
        private string _identificador = string.Empty;
        private bool _estatus = true;
        private int? _idUbicacion = null;
        private string _controlador = string.Empty;
        private string _tipoPuerta = string.Empty;
        private string _velocidad = string.Empty;
        private string _tipoMaquina = string.Empty;
        private string _operador = string.Empty;
        private string _errorMessage = string.Empty;

        public NuevoEquipoViewModel(ILoggingService logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Marca del equipo
        /// </summary>
        public string Marca
        {
            get => _marca;
            set
            {
                SetProperty(ref _marca, value);
            }
        }

        /// <summary>
        /// Año de creación (como texto para el TextBox)
        /// </summary>
        public string CreadoText
        {
            get => _creadoText;
            set
            {
                SetProperty(ref _creadoText, value);
            }
        }

        /// <summary>
        /// Obtiene el año de creación como entero, o null si está vacío o no es un año razonable
        /// (al crear se guarda como 0 = sin dato)
        /// </summary>
        public int? Creado
        {
            get
            {
                if (int.TryParse(CreadoText, out var result) && result >= 1900 && result <= 2100)
                {
                    return result;
                }
                return null;
            }
        }

        /// <summary>
        /// Número de paradas (como texto para el TextBox)
        /// </summary>
        public string ParadasText
        {
            get => _paradasText;
            set => SetProperty(ref _paradasText, value);
        }

        /// <summary>
        /// Obtiene el número de paradas como entero, o 0 si no es válido
        /// </summary>
        public int Paradas
        {
            get
            {
                if (int.TryParse(ParadasText, out var result) && result >= 0)
                {
                    return result;
                }
                return 0;
            }
        }

        /// <summary>
        /// Capacidad en kilogramos (como texto para el TextBox)
        /// </summary>
        public string KilogramosText
        {
            get => _kilogramosText;
            set => SetProperty(ref _kilogramosText, value);
        }

        /// <summary>
        /// Obtiene la capacidad en kilogramos como entero, o 0 si no es válido
        /// </summary>
        public int Kilogramos
        {
            get
            {
                if (int.TryParse(KilogramosText, out var result) && result >= 0)
                {
                    return result;
                }
                return 0;
            }
        }

        /// <summary>
        /// Capacidad de personas (como texto para el TextBox)
        /// </summary>
        public string PersonasText
        {
            get => _personasText;
            set => SetProperty(ref _personasText, value);
        }

        /// <summary>
        /// Obtiene la capacidad de personas como entero, o 0 si no es válido
        /// </summary>
        public int Personas
        {
            get
            {
                if (int.TryParse(PersonasText, out var result) && result >= 0)
                {
                    return result;
                }
                return 0;
            }
        }

        /// <summary>
        /// Descripción del equipo
        /// </summary>
        public string Descripcion
        {
            get => _descripcion;
            set => SetProperty(ref _descripcion, value);
        }

        /// <summary>
        /// Identificador único del equipo
        /// </summary>
        public string Identificador
        {
            get => _identificador;
            set
            {
                SetProperty(ref _identificador, value);
            }
        }

        /// <summary>
        /// Estatus del equipo
        /// </summary>
        public bool Estatus
        {
            get => _estatus;
            set => SetProperty(ref _estatus, value);
        }

        /// <summary>
        /// ID de ubicación del equipo (opcional)
        /// </summary>
        public int? IdUbicacion
        {
            get => _idUbicacion;
            set => SetProperty(ref _idUbicacion, value);
        }

        /// <summary>
        /// Controlador del equipo
        /// </summary>
        public string Controlador
        {
            get => _controlador;
            set => SetProperty(ref _controlador, value);
        }

        /// <summary>
        /// Tipo de puerta del equipo
        /// </summary>
        public string TipoPuerta
        {
            get => _tipoPuerta;
            set => SetProperty(ref _tipoPuerta, value);
        }

        /// <summary>
        /// Velocidad del equipo
        /// </summary>
        public string Velocidad
        {
            get => _velocidad;
            set => SetProperty(ref _velocidad, value);
        }

        /// <summary>
        /// Tipo de máquina del equipo
        /// </summary>
        public string TipoMaquina
        {
            get => _tipoMaquina;
            set => SetProperty(ref _tipoMaquina, value);
        }

        /// <summary>
        /// Operador del equipo
        /// </summary>
        public string Operador
        {
            get => _operador;
            set => SetProperty(ref _operador, value);
        }

        /// <summary>
        /// Mensaje de error para mostrar al usuario
        /// </summary>
        public string ErrorMessage
        {
            get => _errorMessage;
            set
            {
                if (SetProperty(ref _errorMessage, value))
                {
                    OnPropertyChanged(nameof(HasError));
                }
            }
        }

        /// <summary>
        /// Indica si hay un mensaje de error activo
        /// </summary>
        public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

        /// <summary>
        /// Siempre se puede guardar: ningún campo es obligatorio para crear un equipo.
        /// Lo único que las operaciones necesitan es el identificador (liga el equipo con sus
        /// clientes en relaciones_equipo_cliente), y si se deja vacío la BD genera el siguiente
        /// consecutivo; su unicidad la valida fn_equipos_gestionar.
        /// </summary>
        public bool CanSave => true;

        /// <summary>
        /// Valida los datos del formulario. Solo quedan los límites que la BD rechazaría
        /// (equipos.marca es VARCHAR(100)).
        /// </summary>
        /// <returns>True si los datos son válidos, false en caso contrario</returns>
        public bool ValidateForm()
        {
            ErrorMessage = string.Empty;

            if (!string.IsNullOrWhiteSpace(Marca) && Marca.Trim().Length > 100)
            {
                ErrorMessage = "La marca no puede tener más de 100 caracteres.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Limpia los datos del formulario
        /// </summary>
        public void ClearForm()
        {
            IdEquipoEditando = null;
            Marca = string.Empty;
            CreadoText = string.Empty;
            ParadasText = string.Empty;
            KilogramosText = string.Empty;
            PersonasText = string.Empty;
            Descripcion = string.Empty;
            Identificador = string.Empty;
            Estatus = true;
            IdUbicacion = null;
            Controlador = string.Empty;
            TipoPuerta = string.Empty;
            Velocidad = string.Empty;
            TipoMaquina = string.Empty;
            Operador = string.Empty;
            ErrorMessage = string.Empty;
        }

        /// <summary>
        /// Carga los datos de un equipo existente en el formulario para editarlo.
        /// El identificador se conserva pero no puede sugerirse de nuevo (ya está asignado).
        /// </summary>
        public void CargarDesde(EquipoDto equipo)
        {
            IdEquipoEditando = equipo.IdEquipo;
            Marca = equipo.Marca ?? string.Empty;
            CreadoText = equipo.Creado?.ToString() ?? string.Empty;
            ParadasText = equipo.Paradas?.ToString() ?? string.Empty;
            KilogramosText = equipo.Kilogramos?.ToString() ?? string.Empty;
            PersonasText = equipo.Personas?.ToString() ?? string.Empty;
            Descripcion = equipo.Descripcion ?? string.Empty;
            Identificador = equipo.Identificador ?? string.Empty;
            Estatus = equipo.Estatus ?? true;
            IdUbicacion = equipo.IdUbicacion;
            Controlador = equipo.Controlador ?? string.Empty;
            TipoPuerta = equipo.TipoPuerta ?? string.Empty;
            Velocidad = equipo.Velocidad ?? string.Empty;
            TipoMaquina = equipo.TipoMaquina ?? string.Empty;
            Operador = equipo.Operador ?? string.Empty;
            ErrorMessage = string.Empty;
        }
    }
}
