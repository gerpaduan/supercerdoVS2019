// "Contactar soporte" de Cobros con tarjeta (Mercado Pago Point por titular, etapa 5, 2026-12-18): arma el mail que le llega
// a soporte con el mensaje del administrador y un diagnostico del estado de Mercado Pago de su empresa.
//
// SEGURIDAD (regla del usuario: "nunca loguear tokens"): el diagnostico es una LISTA BLANCA por construccion. Solo viaja lo
// que declara MpSoporteDiagnostico.Lineas(): contadores, estados, fechas y nombres de variables faltantes. Ningun campo
// toma tokens, codes, verifiers, claves ni el texto de errores de Mercado Pago (UltimoError), y MpSoporteTests lo verifica
// con una cuenta cargada de tokens de mentira. Quien agregue un dato nuevo lo agrega ahi, a conciencia.
//
// El numero de caso vive solo en el mail y en el log (sin tabla de casos: decision del 2026-12-18 en docs/DECISIONS.md).
// Piezas: este archivo (reglas puras con tests), MercadoPagoAyudaController (pantallas), MpSoporteMailSmtp (envio real).
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Entidades;

namespace WebCore.Services.MercadoPago
{
    public sealed class MpSoporteDiagnostico
    {
        public string Version { get; init; } = "";
        public int IdEmpresa { get; init; }
        public int? IdUsuario { get; init; }
        // Clave de contexto de la pantalla desde la que se pidio ayuda (solo claves conocidas, ver MpSoporte.PantallaValida).
        public string Pantalla { get; init; } = "";
        public int? IdTitular { get; init; }
        public string EstadoCuenta { get; init; } = "";
        public bool? LiveMode { get; init; }
        public bool? PermiteRenovar { get; init; }
        public DateTime? ConexionVenceUtc { get; init; }
        public DateTime? UltimoErrorUtc { get; init; }
        public int PasoAsistente { get; init; }
        public int PointsCargados { get; init; }
        public int PointsVinculados { get; init; }
        public int PointsListos { get; init; }
        public int PointsProbados { get; init; }
        public int PcsConPoint { get; init; }
        public bool ServidorConfigurado { get; init; }
        // Solo NOMBRES de variables de entorno (MercadoPagoSettings.Faltantes), nunca valores.
        public List<string> VariablesFaltantes { get; init; } = new();
        // Cobros de los ultimos 7 dias por estado (solo cantidades).
        public SortedDictionary<string, int> CobrosPorEstado { get; init; } = new(StringComparer.Ordinal);

        // LISTA BLANCA: lo unico que sale en el mail y en la pantalla "esto es lo que se manda".
        public IReadOnlyList<KeyValuePair<string, string>> Lineas()
        {
            string Fecha(DateTime? utc) => utc.HasValue ? DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : "-";
            string SiNo(bool? v) => v.HasValue ? (v.Value ? "sí" : "no") : "-";
            string Num(int? v) => v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "-";

            return new List<KeyValuePair<string, string>>
            {
                new("Versión de CarniSys", string.IsNullOrWhiteSpace(Version) ? "-" : Version),
                new("Empresa (n.º)", Num(IdEmpresa)),
                new("Usuario (n.º)", Num(IdUsuario)),
                new("Pantalla", string.IsNullOrWhiteSpace(Pantalla) ? "-" : Pantalla),
                new("Titular (n.º)", Num(IdTitular)),
                new("Estado de la cuenta de Mercado Pago", string.IsNullOrWhiteSpace(EstadoCuenta) ? "-" : EstadoCuenta),
                new("Cuenta real (no de prueba)", SiNo(LiveMode)),
                new("Permite renovar la conexión", SiNo(PermiteRenovar)),
                new("La conexión vence", Fecha(ConexionVenceUtc)),
                new("Último error de la cuenta", Fecha(UltimoErrorUtc)),
                new("Paso del asistente alcanzado", Num(PasoAsistente)),
                new("Points cargados", Num(PointsCargados)),
                new("Points vinculados al aparato", Num(PointsVinculados)),
                new("Points listos para cobrar", Num(PointsListos)),
                new("Points con prueba correcta", Num(PointsProbados)),
                new("PCs con un Point predeterminado", Num(PcsConPoint)),
                new("Servidor configurado para Mercado Pago", SiNo(ServidorConfigurado)),
                new("Variables que faltan en el servidor", VariablesFaltantes.Count == 0 ? "ninguna" : string.Join(", ", VariablesFaltantes)),
                new("Cobros de los últimos 7 días", CobrosPorEstado.Count == 0 ? "ninguno" : string.Join(", ", CobrosPorEstado.Select(c => c.Key + ": " + c.Value.ToString(CultureInfo.InvariantCulture))))
            };
        }
    }

    // Lo que hace falta para mandar el mail (separado del SMTP real para probar sin mandar mails: en local el SMTP es real).
    public interface IMpSoporteMail
    {
        // true si el servidor tiene el SMTP configurado.
        bool Disponible { get; }
        // Manda un mail de soporte. Tira excepcion si falla (el controller la loguea y avisa al usuario).
        void Enviar(string destino, string asunto, string texto, string? responderA, string? nombreResponderA);
    }

    public sealed class MpSoporteMailSmtp : IMpSoporteMail
    {
        public bool Disponible => Utilidades.SmtpMailHelper.IsConfigured();

        public void Enviar(string destino, string asunto, string texto, string? responderA, string? nombreResponderA)
        {
            // Responder A: el admin que escribio, para que soporte le conteste directo.
            Utilidades.SmtpMailHelper.SendMail(
                destino, "Soporte CarniSys", asunto, MailCuerpoHtml.DesdeTexto(texto),
                replyToEmail: Utilidades.SmtpMailHelper.IsValidEmail(responderA ?? "") ? responderA : null,
                replyToName: nombreResponderA);
        }
    }

    // Limite de pedidos de soporte por empresa: un formulario que manda mails no puede ser una manguera (admin con antiforgery,
    // pero igual). En memoria: se reinicia con el sitio, alcanza para frenar un abuso o un doble clic repetido.
    public sealed class MpSoporteLimite
    {
        public const int MaximoPorVentana = 3;
        public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(10);

        private readonly object _lock = new();
        private readonly Dictionary<int, List<DateTime>> _porEmpresa = new();

        // true y lo anota si todavia puede mandar; false si ya llego al maximo en la ventana.
        public bool TryRegistrar(int idEmpresa, DateTime ahoraUtc)
        {
            lock (_lock)
            {
                if (!_porEmpresa.TryGetValue(idEmpresa, out var fechas))
                    _porEmpresa[idEmpresa] = fechas = new List<DateTime>();
                fechas.RemoveAll(f => ahoraUtc - f >= Ventana);
                if (fechas.Count >= MaximoPorVentana) return false;
                fechas.Add(ahoraUtc);
                return true;
            }
        }
    }

    public static class MpSoporte
    {
        public const int MinimoMensaje = 10;
        public const int MaximoMensaje = 2000;
        // Sin 0/O/1/I/L: el numero de caso se dicta o se copia a mano.
        private const string AlfabetoCaso = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        private const int LargoCaso = 5;

        // Ej. "MP-20261218-K7Q2X". Solo identifica el pedido: no se guarda en ninguna tabla.
        public static string NuevoCaso(DateTime ahora)
        {
            var sb = new StringBuilder("MP-").Append(ahora.ToString("yyyyMMdd", CultureInfo.InvariantCulture)).Append('-');
            for (int i = 0; i < LargoCaso; i++)
                sb.Append(AlfabetoCaso[RandomNumberGenerator.GetInt32(AlfabetoCaso.Length)]);
            return sb.ToString();
        }

        // Mensaje del admin: sin caracteres de control, saltos de linea normalizados, largo acotado. error = null si sirve.
        public static (string Texto, string? Error) ValidarMensaje(string? crudo)
        {
            var sb = new StringBuilder();
            foreach (char c in (crudo ?? "").Replace("\r\n", "\n").Replace('\r', '\n'))
            {
                if (c == '\n' || c == '\t' || !char.IsControl(c)) sb.Append(c);
            }
            string texto = sb.ToString().Trim();
            if (texto.Length < MinimoMensaje)
                return (texto, "Contanos qué pasó con un poco más de detalle (al menos " + MinimoMensaje + " letras).");
            if (texto.Length > MaximoMensaje)
                return (texto, "El mensaje es muy largo: el máximo es " + MaximoMensaje + " letras.");
            return (texto, null);
        }

        // Solo se acepta la clave de una pantalla de ayuda conocida; cualquier otra cosa se manda como "otra".
        public static string PantallaValida(string? desde, IEnumerable<string> clavesConocidas) =>
            !string.IsNullOrWhiteSpace(desde) && clavesConocidas.Contains(desde.Trim(), StringComparer.Ordinal) ? desde.Trim() : "otra";

        // Arma el diagnostico (lista blanca) desde los datos que ya tiene la pantalla. cuenta/points/cobros pueden venir
        // vacios (sin titular elegido, o ambiente sin Postgres).
        public static MpSoporteDiagnostico ArmarDiagnostico(
            string version, int idEmpresa, int? idUsuario, string pantalla, int? idTitular,
            MpCuenta? cuenta, IEnumerable<MpPoint> pointsDelTitular, IEnumerable<MpCobro> cobrosRecientes,
            int pcsConPoint, bool servidorConfigurado, IEnumerable<string> variablesFaltantes)
        {
            var points = pointsDelTitular.ToList();
            var porEstado = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var cobro in cobrosRecientes.Where(c => !idTitular.HasValue || c.IdTitular == idTitular.Value))
            {
                string estado = string.IsNullOrWhiteSpace(cobro.Estado) ? "sin_estado" : cobro.Estado;
                porEstado[estado] = porEstado.GetValueOrDefault(estado) + 1;
            }

            return new MpSoporteDiagnostico
            {
                Version = version,
                IdEmpresa = idEmpresa,
                IdUsuario = idUsuario,
                Pantalla = pantalla,
                IdTitular = idTitular,
                EstadoCuenta = cuenta == null ? MpCuenta.EstadoSinConectar : (cuenta.TieneTokens ? cuenta.Estado : MpCuenta.EstadoSinConectar),
                LiveMode = cuenta?.LiveMode,
                PermiteRenovar = cuenta == null ? null : cuenta.PermiteRenovar,
                ConexionVenceUtc = cuenta?.TokenExpiraUtc,
                UltimoErrorUtc = cuenta?.UltimoErrorUtc,
                PasoAsistente = cuenta?.AsistentePaso ?? 0,
                PointsCargados = points.Count,
                PointsVinculados = points.Count(p => p.Vinculado),
                PointsListos = points.Count(p => p.Vinculado && p.Activo && p.EnModoPdv),
                PointsProbados = points.Count(p => MpPointsService.PruebaFueCorrecta(p.UltimaPruebaResultado)),
                PcsConPoint = pcsConPoint,
                ServidorConfigurado = servidorConfigurado,
                VariablesFaltantes = variablesFaltantes.ToList(),
                CobrosPorEstado = porEstado
            };
        }

        // Asunto y cuerpo (texto plano) del mail para soporte.
        public static (string Asunto, string Texto) ArmarMail(string caso, MpSoporteDiagnostico diagnostico, string mensaje, string nombreUsuario, string? emailUsuario)
        {
            var sb = new StringBuilder();
            sb.Append("Caso ").Append(caso).Append("\n\n");
            sb.Append("Escribe: ").Append(string.IsNullOrWhiteSpace(nombreUsuario) ? "(sin nombre)" : nombreUsuario.Trim());
            sb.Append(" · ").Append(string.IsNullOrWhiteSpace(emailUsuario) ? "(sin mail cargado)" : emailUsuario.Trim()).Append("\n\n");
            sb.Append("Mensaje:\n").Append(mensaje).Append("\n\n");
            sb.Append("Diagnóstico:\n");
            foreach (var linea in diagnostico.Lineas())
                sb.Append("- ").Append(linea.Key).Append(": ").Append(linea.Value).Append('\n');
            return ("CarniSys · Mercado Pago · " + caso + " · empresa " + diagnostico.IdEmpresa.ToString(CultureInfo.InvariantCulture), sb.ToString());
        }
    }
}
