using System.Runtime.Serialization;

namespace CarniSys.PrintAgent
{
    [DataContract]
    public class AgentConfig
    {
        [DataMember(Name = "printerName")]
        public string PrinterName { get; set; }

        [DataMember(Name = "ticketMm")]
        public int TicketMm { get; set; }

        // Desde 2.3.0 (2026-12-19): sitios desde los que la web puede pedirle actualizarse o instalar el agente de balanza.
        [DataMember(Name = "actualizacion")]
        public ActualizacionConfig Actualizacion { get; set; }
    }

    // Mismo formato que el del agente de balanza. Por defecto VerificacionAgentes.OrigenesPorDefecto (carnisys.com); las instalaciones
    // en red local (Servidor SM, San Lorenzo) se agregan a mano en config.json.
    [DataContract]
    public sealed class ActualizacionConfig
    {
        [DataMember(Name = "origenesPermitidos")]
        public System.Collections.Generic.List<string> OrigenesPermitidos { get; set; }
    }
}
