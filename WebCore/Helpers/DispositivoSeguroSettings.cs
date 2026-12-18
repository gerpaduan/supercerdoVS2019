// Configuracion de "dispositivos seguros" que depende del servidor (2026-12-16, ver docs/DECISIONS.md "Identidad propia
// de la PC en el agente de impresion"). Se lee de WebCore.dll.config (appSettings), igual que Passkeys:*. Todo opcional.
namespace WebCore.Helpers
{
    public static class DispositivoSeguroSettings
    {
        // Acepta todavia el codigo de procesador viejo (ProcessorId del agente 2.1 o anterior) como dispositivo seguro.
        // Default true: al publicar, las PCs autorizadas por ese codigo siguen entrando hasta que se actualice su agente y
        // un admin apruebe la PC nueva. Con "false" ese codigo deja de servir para ingresar y no se puede cargar a mano.
        public static bool AceptarCodigoProcesador =>
            !string.Equals(Leer("DispositivoSeguro:AceptarCodigoProcesador").Trim(), "false", StringComparison.OrdinalIgnoreCase);

        // Origenes (esquema://host[:puerto]) desde los que vale la firma del agente, separados por coma. Vacio = el origen
        // con el que llega el pedido (ver IdentidadPc.OrigenesDelPedido). Conviene cargarlo en servidores detras de un proxy.
        public static IReadOnlyCollection<string> Origenes
        {
            get
            {
                return Leer("DispositivoSeguro:Origenes")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(o => o.TrimEnd('/'))
                    .ToList();
            }
        }

        private static string Leer(string clave)
        {
            return System.Configuration.ConfigurationManager.AppSettings[clave] ?? "";
        }
    }
}
