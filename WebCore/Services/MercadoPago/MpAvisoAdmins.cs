// Aviso por mail a los administradores de una empresa cuando la cuenta de Mercado Pago de un titular queda "vencida"
// (2026-12-15, regla del usuario: invalid_grant -> cuenta vencida + mail al admin). Interfaz aparte para probar
// MpTokenService sin mandar mails (ver memoria: el SMTP del entorno local es real).
using Utilidades;

namespace WebCore.Services.MercadoPago
{
    public interface IMpAvisoAdmins
    {
        void AvisarCuentaVencida(int idEmpresa, int idTitular, string motivo);
        // Cobro con el Point que necesita que lo mire un admin (monto distinto, venta que no se pudo crear...).
        void AvisarCobroARevisar(int idEmpresa, int idCobro, string motivo);
    }

    public sealed class MpAvisoAdminsMail : IMpAvisoAdmins
    {
        private readonly ILogger<MpAvisoAdminsMail> _log;

        public MpAvisoAdminsMail(ILogger<MpAvisoAdminsMail> log)
        {
            _log = log;
        }

        public void AvisarCuentaVencida(int idEmpresa, int idTitular, string motivo)
        {
            if (!SmtpMailHelper.IsConfigured())
            {
                _log.LogWarning("Mercado Pago: cuenta vencida del titular {IdTitular} (empresa {IdEmpresa}) sin aviso por mail: SMTP sin configurar.", idTitular, idEmpresa);
                return;
            }

            // Corre fuera de un pedido web (job diario): contexto de empresa fijo para que la RLS filtre por ella.
            var empresa = new EmpresaFija(idEmpresa);
            var titular = Infrastructure.NegocioFactory.CrearTitularFiscal(empresa)?.Obtener(idTitular);
            string nombreTitular = titular == null ? "n.º " + idTitular : (titular.RazonSocial + " (CUIT " + titular.Cuit + ")");
            var admins = Infrastructure.NegocioFactory.CrearUsuario(empresa).ListarAdministradoresActivos(idEmpresa)
                .Where(u => SmtpMailHelper.IsValidEmail(u.Email))
                .ToList();
            if (admins.Count == 0)
            {
                _log.LogWarning("Mercado Pago: cuenta vencida del titular {IdTitular} (empresa {IdEmpresa}) sin administradores con mail para avisar.", idTitular, idEmpresa);
                return;
            }

            string texto =
                "La conexión con Mercado Pago del titular de facturación " + nombreTitular + " dejó de funcionar.\n\n" +
                motivo + "\n\n" +
                "Mientras tanto, los Points de ese titular no reciben el monto automáticamente: se puede seguir cobrando " +
                "ingresando el importe a mano en el Point.\n\n" +
                "Para reconectarla: Configuración > Cobros con tarjeta > \"Volver a conectar\".";
            foreach (var admin in admins)
            {
                // Un mail por destinatario: si falla uno, los demas igual reciben el aviso.
                try
                {
                    SmtpMailHelper.SendMail(admin.Email, admin.Nombre, "CarniSys: hay que volver a conectar Mercado Pago", MailCuerpoHtml.DesdeTexto(texto));
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Mercado Pago: fallo el mail de cuenta vencida al admin {IdUsuario} (empresa {IdEmpresa}).", admin.Id, idEmpresa);
                }
            }
        }

        public void AvisarCobroARevisar(int idEmpresa, int idCobro, string motivo)
        {
            if (!SmtpMailHelper.IsConfigured())
            {
                _log.LogWarning("Mercado Pago: cobro {IdCobro} (empresa {IdEmpresa}) para revisar sin aviso por mail: SMTP sin configurar.", idCobro, idEmpresa);
                return;
            }

            var empresa = new EmpresaFija(idEmpresa);
            var admins = Infrastructure.NegocioFactory.CrearUsuario(empresa).ListarAdministradoresActivos(idEmpresa)
                .Where(u => SmtpMailHelper.IsValidEmail(u.Email))
                .ToList();
            if (admins.Count == 0)
            {
                _log.LogWarning("Mercado Pago: cobro {IdCobro} (empresa {IdEmpresa}) para revisar sin administradores con mail.", idCobro, idEmpresa);
                return;
            }

            // Sin datos de tarjeta: el detalle se ve en Configuracion > Cobros con tarjeta > Cobros.
            string texto = motivo + "\n\n" +
                "Revisalo en Configuración > Cobros con tarjeta > Cobros con Mercado Pago (cobro n.º " + idCobro + ").";
            foreach (var admin in admins)
            {
                try
                {
                    SmtpMailHelper.SendMail(admin.Email, admin.Nombre, "CarniSys: hay un cobro con el Point para revisar", MailCuerpoHtml.DesdeTexto(texto));
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Mercado Pago: fallo el mail del cobro {IdCobro} al admin {IdUsuario} (empresa {IdEmpresa}).", idCobro, admin.Id, idEmpresa);
                }
            }
        }

        private sealed class EmpresaFija : IEmpresaContext
        {
            public EmpresaFija(int idEmpresa) { IdEmpresa = idEmpresa; }
            public int IdEmpresa { get; }
        }
    }

    // Contexto de empresa fijo para trabajos fuera de un pedido web (aviso de Mercado Pago, consulta de respaldo,
    // conciliacion): la RLS filtra por esa empresa igual que en un pedido normal.
    public sealed class MpEmpresaFija : IEmpresaContext
    {
        public MpEmpresaFija(int idEmpresa) { IdEmpresa = idEmpresa; }
        public int IdEmpresa { get; }
    }
}
