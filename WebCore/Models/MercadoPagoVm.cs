// Modelos de la pantalla Configuracion > Cobros con tarjeta (Mercado Pago Point por titular, 2026-12-15).
namespace WebCore.Models
{
    public class MercadoPagoIndexVm
    {
        // false en SQL Server (las tablas mp_* son solo Postgres).
        public bool Soportado { get; set; }
        // Variables de entorno de Mercado Pago cargadas en el servidor (sin esto no se puede conectar).
        public bool Configurado { get; set; }
        // Nombres de las variables que faltan (nunca valores), para que el admin se lo pase a soporte.
        public List<string> Faltantes { get; set; } = new();
        public List<MercadoPagoTitularVm> Titulares { get; set; } = new();
        // Primera vez (ningun titular conectado ni con el asistente empezado): se ofrece el asistente arriba de todo.
        public bool OfrecerAsistente { get; set; }
    }

    public class MercadoPagoTitularVm
    {
        public int IdTitular { get; set; }
        public string Nombre { get; set; } = "";
        public long Cuit { get; set; }
        public bool EsPrincipal { get; set; }
        public bool Habilitado { get; set; }
        // null = nunca se conecto.
        public Entidades.MpCuenta? Cuenta { get; set; }
        // Otro titular de la empresa conectado a la misma cuenta de Mercado Pago (se avisa, no se bloquea).
        public string? CompartidaCon { get; set; }

        public string Estado => Cuenta == null || !Cuenta.TieneTokens ? Entidades.MpCuenta.EstadoSinConectar : Cuenta.Estado;

        // Nombre visible de la cuenta: el de /users/me si se pudo leer; si no, el numero de Mercado Pago.
        public string NombreCuenta => Cuenta == null ? ""
            : !string.IsNullOrWhiteSpace(Cuenta.NombreCuenta) ? Cuenta.NombreCuenta!
            : !string.IsNullOrWhiteSpace(Cuenta.MpUserId) ? "Cuenta n.º " + Cuenta.MpUserId : "";
    }

    // Pantalla de Points de un titular (etapa 2, 2026-12-15). Ver MercadoPagoPointsController.
    public class MercadoPagoPointsVm
    {
        public int IdTitular { get; set; }
        public string NombreTitular { get; set; } = "";
        public long Cuit { get; set; }
        public Entidades.MpCuenta? Cuenta { get; set; }
        // La cuenta tiene tokens y no esta vencida: se puede hablar con Mercado Pago.
        public bool CuentaUsable { get; set; }
        public List<MercadoPagoSucursalVm> Sucursales { get; set; } = new();
        public List<Entidades.MpPoint> Points { get; set; } = new();
        // Resultado de "Buscar Points en Mercado Pago" (null = no se busco).
        public List<WebCore.Services.MercadoPago.MpTerminalImportable>? Importables { get; set; }
        public string? ErrorTraer { get; set; }
        // Nombre de los otros titulares (para "Este Point esta cargado en X").
        public Dictionary<int, string> NombresTitulares { get; set; } = new();

        public string NombreSucursal(int? idSucursal) =>
            idSucursal.HasValue ? (Sucursales.FirstOrDefault(s => s.IdSucursal == idSucursal.Value)?.Nombre ?? "Sucursal " + idSucursal) : "";
    }

    // Asistente "Cobros con tarjeta paso a paso" (etapa 4, 2026-12-16). Ver MercadoPagoAsistenteController y
    // Services/MercadoPago/MpAsistente.cs.
    public class MercadoPagoAsistenteTitularesVm
    {
        public bool Soportado { get; set; }
        public List<MercadoPagoTitularVm> Titulares { get; set; } = new();
    }

    public class MercadoPagoAsistenteVm
    {
        public WebCore.Services.MercadoPago.MpPasoAsistente Paso { get; set; }
        public WebCore.Services.MercadoPago.MpAsistenteEstado Estado { get; set; } = new();
        // Variables de entorno de Mercado Pago cargadas (sin esto no se puede conectar).
        public bool Configurado { get; set; }
        // Titular, cuenta, Points, sucursales y (si se busco) los aparatos de su cuenta: lo mismo que la pantalla Points.
        public MercadoPagoPointsVm Datos { get; set; } = new();
        // Paso "Point de cada PC": PCs autorizadas y Points listos de la empresa (de cualquier titular).
        public List<Entidades.MpDispositivoConfig> Pcs { get; set; } = new();
        public List<Entidades.MpPoint> PointsEmpresa { get; set; } = new();

        public int Numero => (int)Paso;
    }

    public class MercadoPagoSucursalVm
    {
        public int IdSucursal { get; set; }
        public string Nombre { get; set; } = "";
        // Sucursal de Mercado Pago creada para este titular en esta sucursal (null = falta crearla).
        public Entidades.MpTienda? Tienda { get; set; }
    }

    // Formulario de la sucursal de Mercado Pago (direccion exacta que pide Mercado Pago).
    public class MercadoPagoTiendaVm
    {
        public int IdTitular { get; set; }
        public string NombreTitular { get; set; } = "";
        public int IdSucursal { get; set; }
        public string NombreSucursal { get; set; } = "";
        public string Calle { get; set; } = "";
        public string Numero { get; set; } = "";
        public string Ciudad { get; set; } = "";
        public string Provincia { get; set; } = "";
        // Texto para no depender de la cultura del navegador: se parsea con punto o coma en el controller.
        public string Latitud { get; set; } = "";
        public string Longitud { get; set; } = "";
        public string? Referencia { get; set; }
        // Se abrio desde el asistente (etapa 4): numero de paso al que vuelve; null = desde la pantalla de Points.
        public int? AsistentePaso { get; set; }
        public string? Error { get; set; }
    }

    // "Cobros con Mercado Pago" (etapa 3, 2026-12-15): cobros del rango y diferencias de la conciliacion.
    public class MercadoPagoCobrosVm
    {
        public bool Soportado { get; set; }
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public int? IdSucursal { get; set; }
        public string? Estado { get; set; }
        public bool IncluirRevisadas { get; set; }
        public List<Entidades.MpCobro> Cobros { get; set; } = new List<Entidades.MpCobro>();
        public List<Entidades.MpConciliacionItem> Diferencias { get; set; } = new List<Entidades.MpConciliacionItem>();
        public Dictionary<int, string> Sucursales { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, string> Titulares { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, string> Points { get; set; } = new Dictionary<int, string>();

        // Texto para el usuario de cada estado de cobro y de cada tipo de diferencia.
        public static string NombreEstado(string? estado) => estado switch
        {
            Entidades.MpCobro.EstadoCreada => "Enviado",
            Entidades.MpCobro.EstadoEnPoint => "En el Point",
            Entidades.MpCobro.EstadoAprobada => "Aprobado",
            Entidades.MpCobro.EstadoRechazada => "Rechazado",
            Entidades.MpCobro.EstadoCancelada => "Cancelado",
            Entidades.MpCobro.EstadoVencida => "Vencido",
            Entidades.MpCobro.EstadoAccionRequerida => "Acción en el Point",
            Entidades.MpCobro.EstadoRevisar => "Para revisar",
            Entidades.MpCobro.EstadoDevuelta => "Devuelto",
            Entidades.MpCobro.EstadoManual => "Ingresado a mano",
            _ => estado ?? ""
        };

        public static string NombreDiferencia(string? tipo) => tipo switch
        {
            Entidades.MpConciliacionItem.TipoAprobadoSinVenta => "Aprobado sin venta",
            Entidades.MpConciliacionItem.TipoPagoSinCobro => "Pago sin cobro en CarniSys",
            Entidades.MpConciliacionItem.TipoMontoDistinto => "Monto distinto",
            Entidades.MpConciliacionItem.TipoCajaCerrada => "Venta con caja cerrada",
            Entidades.MpConciliacionItem.TipoManualProbable => "Manual: coincidencia probable",
            Entidades.MpConciliacionItem.TipoManualSinCoincidencia => "Manual: sin coincidencia",
            Entidades.MpConciliacionItem.TipoVentaAnulada => "Venta eliminada",
            _ => tipo ?? ""
        };

        public static string NombreConciliacion(string? resultado) => resultado switch
        {
            "ok" => "Conciliado",
            "probable" => "Probable",
            "sin_coincidencia" => "Sin coincidencia",
            "diferencia" => "Con diferencia",
            _ => ""
        };
    }

    // Ayuda y soporte (etapa 5, 2026-12-18). Ver MercadoPagoAyudaController y Views/Shared/_MpAyuda.cshtml.
    // Modelo del desplegable "¿Necesitás ayuda?" de cada pantalla.
    public class MpAyudaPanelVm
    {
        // Clave del contexto en mercadopago.es.json ("asistente-3", "cobros-tarjeta", "points", "cobros"...).
        public string Clave { get; set; } = "";
        // Para completar {titular} en los textos y para que "Contactar soporte" lleve el titular.
        public string? Titular { get; set; }
        public int? IdTitular { get; set; }
    }

    public class MercadoPagoPreguntasVm
    {
        public string Desde { get; set; } = "";
        public List<WebCore.Services.MercadoPago.MpAyudaPregunta> Preguntas { get; set; } = new();
        // Ids de las preguntas del contexto desde el que se llego: se muestran primero y abiertas.
        public HashSet<string> Destacadas { get; set; } = new();
        public bool PuedeContactar { get; set; }
    }

    public class MercadoPagoContactoVm
    {
        public string Desde { get; set; } = "";
        public int? IdTitular { get; set; }
        public string NombreTitular { get; set; } = "";
        public string Mensaje { get; set; } = "";
        public string? Error { get; set; }
        // Hay casilla de soporte valida y SMTP configurado en el servidor.
        public bool Disponible { get; set; }
        // Lo que se manda ademas del mensaje (lista blanca de MpSoporteDiagnostico), para que el admin lo vea antes de enviar.
        public IReadOnlyList<KeyValuePair<string, string>> Diagnostico { get; set; } = new List<KeyValuePair<string, string>>();
    }

    public class MercadoPagoCobroDetalleVm
    {
        public Entidades.MpCobro Cobro { get; set; } = new Entidades.MpCobro();
        public List<Contratos.MpCobroEventoFila> Eventos { get; set; } = new List<Contratos.MpCobroEventoFila>();
        public Dictionary<int, string> Sucursales { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, string> Titulares { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, string> Points { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, string> Usuarios { get; set; } = new Dictionary<int, string>();
    }
}
