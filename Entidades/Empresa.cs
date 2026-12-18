using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Entidades
{
    public class Empresa
    {
        public int IdEmpresa { get; set; }
        public string RazonSocialAfip { get; set; }
        public long Cuit { get; set; }
        public string NombreFantasia { get; set; }
        public string Slogan1 { get; set; }
        public string Slogan2 { get; set; }
        public string Slogan3 { get; set; }
        public long Iibb { get; set; }
        public string CondicionIVA { get; set; }
        public DateTime InicioActividad { get; set; }
        public string TenantSlug { get; set; }
        public string Domicilio { get; set; }
        public string Ciudad { get; set; }
        public string Pais { get; set; }
        public string Telefono { get; set; }
        public string Email { get; set; }
        public string BasePath { get; set; }
        public bool EsRRII { get; set; }
        public string NombreCertificado_pfx { get; set; }
        public string Entorno_HOMO_PROD { get; set; }
        public string BaseDatosNombre { get; set; }
        public byte Activa { get; set; }
        public string Observaciones { get; set; }

        // Item 6 (2026-09-11, ver docs/DECISIONS.md): clasificacion admin de la empresa, no
        // autoservicio -- default false en todas, true solo para la carniceria propia real
        // (CUIT 20306210786). No se exponen en "Mi Empresa" (Datos/Empresa.cs, DatosPostgres/
        // EmpresaPg.cs) -- ese flujo excluye deliberadamente campos fiscales/infra.
        public bool EmpresaPropia { get; set; }
        public bool EsCarniceria { get; set; }

        // Empresa demo (2026-12-18, ver docs/DECISIONS.md "Empresas demo para mostrar a clientes"):
        // empresa de prueba para mostrarle el sistema a un cliente. La base (CHECK
        // ck_empresas_demo_solo_homologacion) la obliga a facturar en homologacion de AFIP. Solo la
        // lee/escribe Administracion del sistema (DatosPostgres/SystemAdministrationPg.cs).
        public bool EsDemo { get; set; }

        // Horario laboral (2 jornadas diarias, ver LoginController.EstaDentroDelHorarioPermitido).
        // Default 00:00-23:59 = sin restriccion real hasta que el admin de la empresa las acote.
        public TimeSpan HorarioDiurnoDesde { get; set; }
        public TimeSpan HorarioDiurnoHasta { get; set; }
        public TimeSpan HorarioTardeDesde { get; set; }
        public TimeSpan HorarioTardeHasta { get; set; }

        // Login solo desde dispositivos seguros (2026-09-19): exige dispositivo autorizado a todos los
        // usuarios no-admin de la empresa. Default false (no cambia nada hasta que el admin lo active).
        public bool ExigirDispositivoSeguro { get; set; }
    }

}
