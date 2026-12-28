namespace WebCore.Models
{
    // Pantalla "Este dispositivo no esta autorizado" (login solo desde dispositivos seguros,
    // 2026-09-19, ver docs/DECISIONS.md): se muestra despues de poner bien la clave, sin sesion
    // emitida todavia.
    public class DispositivoNoAutorizadoVm
    {
        public string UsuarioNombre { get; set; } = "";
        public bool TieneEmail { get; set; }
        public string EmailEnmascarado { get; set; } = "";
        public bool SmtpConfigurado { get; set; }
        public bool CodigoEnviado { get; set; }

        // Solicitud de autorizacion al administrador (2026-10-02, Fase 1c). CodigoDispositivo es el
        // "numero de serie" de este navegador (web:<hash>), tal cual lo cargaria el admin a mano en
        // /DispositivosSeguros.
        public string CodigoDispositivo { get; set; } = "";

        // Como esta el pedido al administrador (2026-12-28): segun esto la pantalla ofrece las vias para autorizar, espera
        // la aprobacion o avisa que ya puede ingresar.
        public Negocio.DispositivoSeguro.EstadoAutorizacion Estado { get; set; }
        public string NombreDispositivo { get; set; } = "";

        // Login por el que entro: el de su empresa (/Login/{cuit}) o el general.
        public string UrlLogin { get; set; } = "";

        // El agente de impresion 2.2.0+ firmo: lo que se autorice (por mail o por el administrador) es la PC, no solo este
        // navegador (2026-12-16, Helpers/IdentidadPc.cs). UrlAgente: descarga publica del agente, para la PC que no lo tiene.
        public bool EsPc { get; set; }
        public string UrlAgente { get; set; } = "";

        public string? Error { get; set; }
        public string? Success { get; set; }
    }
}
