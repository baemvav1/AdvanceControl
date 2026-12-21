using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Advance_Control.Models
{
    /// <summary>Timbres de la cuenta Bilkon de una entidad (respuesta de api/configuracion-emisor/fel/probar).</summary>
    public class FelTimbresDto
    {
        [JsonPropertyName("valida")]
        public bool Valida { get; set; }

        [JsonPropertyName("mensaje")]
        public string Mensaje { get; set; } = string.Empty;

        [JsonPropertyName("timbresRestantes")]
        public int TimbresRestantes { get; set; }

        [JsonPropertyName("paquetes")]
        public List<FelPaqueteTimbresDto> Paquetes { get; set; } = new();
    }

    /// <summary>Un paquete de timbres comprado en Bilkon.</summary>
    public class FelPaqueteTimbresDto
    {
        [JsonPropertyName("paquete")]
        public string? Paquete { get; set; }

        [JsonPropertyName("enUso")]
        public bool EnUso { get; set; }

        [JsonPropertyName("vigente")]
        public bool Vigente { get; set; }

        [JsonPropertyName("fechaVencimiento")]
        public DateTime? FechaVencimiento { get; set; }

        [JsonPropertyName("timbres")]
        public int Timbres { get; set; }

        [JsonPropertyName("timbresUsados")]
        public int TimbresUsados { get; set; }

        [JsonPropertyName("timbresRestantes")]
        public int TimbresRestantes { get; set; }
    }
}
