using System;
using System.Globalization;
using System.Linq;
using System.Management;

namespace CarniSys.PrintAgent
{
    // Lo que Windows informa de una impresora (WMI: Win32_Printer y Win32_PrintJob). null en un campo = Windows no lo informo.
    internal sealed class DatosImpresoraWindows
    {
        public bool Instalada;
        public int? EstadoExtendido;   // Win32_Printer.ExtendedPrinterStatus
        public int? EstadoBasico;      // Win32_Printer.PrinterStatus
        public int? ErrorDetectado;    // Win32_Printer.DetectedErrorState
        public int TicketsEnCola;
        public int TicketsConError;
    }

    // Resultado del ultimo ticket que mando la web (o la prueba). Ok = Windows lo acepto; si la impresora esta apagada queda en la
    // cola (eso lo detecta la consulta de la cola, no este resultado).
    internal sealed class ResultadoTicket
    {
        public bool Ok;
        public string Mensaje;
        public DateTime Fecha;
        public string Impresora;
    }

    // Estado listo para mostrar: color, titulo corto y una linea de que hacer.
    internal sealed class EstadoImpresoraInfo
    {
        public EstadoImpresora Estado;
        public string Titulo;
        public string Detalle;
    }

    // Consulta el estado de la impresora a Windows y lo traduce a lo que ve el usuario (icono de la bandeja y ventana de
    // configuracion). Valores de los codigos segun la documentacion de Microsoft de Win32_Printer / Win32_PrintJob (2026-12-10).
    // Limite conocido: muchas impresoras termicas con driver generico no informan papel ni tapa; Windows solo sabe si esta
    // conectada y si hay tickets trabados en la cola.
    internal static class MonitorImpresora
    {
        // ExtendedPrinterStatus
        private const int ExtDetenida = 6;      // Stopped Printing
        private const int ExtDesconectada = 7;  // Offline
        private const int ExtPausada = 8;       // Paused
        private const int ExtError = 9;         // Error
        private const int ExtNoDisponible = 11; // Not Available
        // PrinterStatus
        private const int BasicoDesconectada = 7; // Offline
        // DetectedErrorState
        private const int ErrPocoPapel = 3;
        private const int ErrSinPapel = 4;
        private const int ErrTapaAbierta = 7;
        private const int ErrAtascada = 8;
        private const int ErrDesconectada = 9;
        private const int ErrServicio = 10;
        // Win32_PrintJob.StatusMask: Error | Offline | Paperout | User_Intervention_Req
        private const int MascaraTrabajoConError = 0x2 | 0x20 | 0x40 | 0x400;
        // Desde cuantos tickets esperando se avisa (uno solo es normal mientras imprime).
        private const int TicketsEnColaParaAvisar = 2;

        // Consulta a Windows (WMI, ~100-500 ms: llamar fuera del hilo de la ventana). Devuelve null si WMI fallo.
        public static DatosImpresoraWindows Consultar(string impresora)
        {
            if (string.IsNullOrWhiteSpace(impresora)) return null;

            try
            {
                var datos = new DatosImpresoraWindows();

                // Se traen todas y se compara el nombre en C#: evita escapar barras y comillas de nombres de red en WQL.
                using (var busqueda = new ManagementObjectSearcher("SELECT Name, PrinterStatus, ExtendedPrinterStatus, DetectedErrorState FROM Win32_Printer"))
                using (ManagementObjectCollection resultados = busqueda.Get())
                {
                    foreach (ManagementObject objeto in resultados)
                    {
                        using (objeto)
                        {
                            if (!string.Equals(Convert.ToString(objeto["Name"]), impresora, StringComparison.OrdinalIgnoreCase)) continue;
                            datos.Instalada = true;
                            datos.EstadoExtendido = Entero(objeto["ExtendedPrinterStatus"]);
                            datos.EstadoBasico = Entero(objeto["PrinterStatus"]);
                            datos.ErrorDetectado = Entero(objeto["DetectedErrorState"]);
                        }
                    }
                }

                if (!datos.Instalada) return datos;

                // Win32_PrintJob.Name no tiene formato documentado; en Windows 10/11 es "<impresora>, <id>" (verificado en esta PC
                // 2026-12-10). Si cambiara, la cola simplemente no se cuenta (no da falsos errores).
                using (var busqueda = new ManagementObjectSearcher("SELECT Name, StatusMask FROM Win32_PrintJob"))
                using (ManagementObjectCollection resultados = busqueda.Get())
                {
                    foreach (ManagementObject objeto in resultados)
                    {
                        using (objeto)
                        {
                            string nombre = Convert.ToString(objeto["Name"]) ?? string.Empty;
                            int coma = nombre.LastIndexOf(", ", StringComparison.Ordinal);
                            if (coma <= 0 || !string.Equals(nombre.Substring(0, coma), impresora, StringComparison.OrdinalIgnoreCase)) continue;
                            datos.TicketsEnCola++;
                            if (((Entero(objeto["StatusMask"]) ?? 0) & MascaraTrabajoConError) != 0) datos.TicketsConError++;
                        }
                    }
                }

                return datos;
            }
            catch (Exception ex)
            {
                AgentLog.Warn("No se pudo consultar a Windows el estado de la impresora: " + ex.Message);
                return null;
            }
        }

        // Traduce todo a un estado para el usuario. Puro (sin Windows ni hora actual): el orden de las reglas es la prioridad.
        // ultimo: solo cuenta si es de la misma impresora.
        public static EstadoImpresoraInfo Clasificar(string impresora, bool servidorActivo, DatosImpresoraWindows datos, ResultadoTicket ultimo)
        {
            if (!servidorActivo)
            {
                return Info(EstadoImpresora.Error, "El agente no puede recibir tickets",
                    "Otro programa usa el puerto " + LocalPrintServer.Puerto + ". Se reintenta solo; si sigue, reiniciá la PC.");
            }

            if (string.IsNullOrWhiteSpace(impresora))
            {
                return Info(EstadoImpresora.SinConfigurar, "Sin impresora elegida", "Elegí la impresora de tickets en «Configurar impresora».");
            }

            if (ultimo != null && !string.Equals(ultimo.Impresora, impresora, StringComparison.OrdinalIgnoreCase)) ultimo = null;
            string cola = datos != null && datos.TicketsEnCola > 0 ? " Hay " + Tickets(datos.TicketsEnCola) + " en la cola de Windows." : string.Empty;

            if (datos != null)
            {
                if (!datos.Instalada)
                {
                    return Info(EstadoImpresora.Error, "La impresora no está instalada",
                        "«" + impresora + "» ya no aparece en Windows. Elegí otra en «Configurar impresora».");
                }

                if (datos.EstadoExtendido == ExtDesconectada || datos.EstadoExtendido == ExtNoDisponible
                    || datos.EstadoBasico == BasicoDesconectada || datos.ErrorDetectado == ErrDesconectada)
                {
                    return Info(EstadoImpresora.Error, "Impresora desconectada", "Revisá el cable USB y que esté prendida." + cola);
                }

                switch (datos.ErrorDetectado)
                {
                    case ErrSinPapel: return Info(EstadoImpresora.Error, "Sin papel", "Poné un rollo nuevo." + cola);
                    case ErrTapaAbierta: return Info(EstadoImpresora.Error, "Tapa abierta", "Cerrá la tapa de la impresora." + cola);
                    case ErrAtascada: return Info(EstadoImpresora.Error, "Papel atascado", "Abrí la tapa y acomodá el rollo." + cola);
                    case ErrServicio: return Info(EstadoImpresora.Error, "La impresora pide revisión", "Apagala y prendela; si sigue, llamá a soporte." + cola);
                }

                if (datos.EstadoExtendido == ExtError || datos.EstadoExtendido == ExtDetenida)
                {
                    return Info(EstadoImpresora.Error, "La impresora tiene un error",
                        "Revisá que esté prendida, conectada, con papel y la tapa cerrada." + cola);
                }

                if (datos.TicketsConError > 0)
                {
                    return Info(EstadoImpresora.Error, "Tickets trabados en la cola",
                        "Hay " + Tickets(datos.TicketsEnCola) + " sin imprimir. Revisá la impresora; si no salen, vaciá la cola en Windows.");
                }

                if (datos.EstadoExtendido == ExtPausada)
                {
                    return Info(EstadoImpresora.Atencion, "Impresora pausada en Windows", "Reanudala en Configuración › Impresoras." + cola);
                }

                if (datos.ErrorDetectado == ErrPocoPapel)
                {
                    return Info(EstadoImpresora.Atencion, "Queda poco papel", "Tené un rollo a mano." + cola);
                }

                if (datos.TicketsEnCola >= TicketsEnColaParaAvisar)
                {
                    return Info(EstadoImpresora.Atencion, Tickets(datos.TicketsEnCola) + " esperando", "Si no salen, revisá la impresora.");
                }
            }

            if (ultimo != null && !ultimo.Ok)
            {
                return Info(EstadoImpresora.Error, "El último ticket no salió",
                    ultimo.Fecha.ToString("HH:mm", CultureInfo.InvariantCulture) + ": " + ultimo.Mensaje);
            }

            string detalle = ultimo != null
                ? "Último ticket enviado a las " + ultimo.Fecha.ToString("HH:mm", CultureInfo.InvariantCulture) + "."
                : "Todavía no se imprimió ningún ticket desde que se abrió el agente.";
            if (datos == null) detalle += " (Windows no informó el estado.)";
            return Info(EstadoImpresora.Lista, "Lista para imprimir", detalle);
        }

        private static string Tickets(int cantidad)
        {
            return cantidad == 1 ? "1 ticket" : cantidad + " tickets";
        }

        private static EstadoImpresoraInfo Info(EstadoImpresora estado, string titulo, string detalle)
        {
            return new EstadoImpresoraInfo { Estado = estado, Titulo = titulo, Detalle = detalle };
        }

        private static int? Entero(object valor)
        {
            if (valor == null) return null;
            try { return Convert.ToInt32(valor, CultureInfo.InvariantCulture); }
            catch (Exception) { return null; }
        }
    }
}
