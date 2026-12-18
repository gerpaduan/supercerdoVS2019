// Reglas de la pantalla "Eliminar empresa" (2026-12-18, ver docs/03-modulos/administracion-sistema.md
// "Borrado de empresas"): que escribio el superadministrador para confirmar y que impide el borrado.
// Logica pura (sin base) para poder testearla. Las mismas reglas duras las vuelve a verificar la
// funcion empresa_borrar de la base: esto es para explicarle al usuario, no la unica barrera.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WebCore.Helpers
{
    public static class BorradoEmpresaReglas
    {
        // Horas que vale una copia para habilitar el borrado de una empresa real, si la configuracion no
        // dice otra cosa (SystemAdministration:BorradoEmpresaHorasValidezCopia).
        public const int HorasValidezCopiaPorDefecto = 24;

        // Datos de la empresa que hacen falta para decidir.
        public sealed class EstadoEmpresa
        {
            public int IdEmpresa { get; set; }
            public bool EsDemo { get; set; }
            public bool Activa { get; set; }
            public bool EmpresaPropia { get; set; }
            public DateTime? UltimaCopiaUtc { get; set; }
        }

        // true si lo escrito es el CUIT (con o sin guiones/espacios) o la razon social (sin importar
        // mayusculas ni espacios de mas). Vacio nunca confirma.
        public static bool ConfirmacionCoincide(string escrito, long cuit, string razonSocial)
        {
            if (string.IsNullOrWhiteSpace(escrito))
                return false;

            string soloDigitos = new string(escrito.Where(char.IsDigit).ToArray());
            bool pareceCuit = escrito.All(c => char.IsDigit(c) || c == '-' || c == ' ' || c == '.');
            if (pareceCuit && cuit > 0 && soloDigitos == cuit.ToString(System.Globalization.CultureInfo.InvariantCulture))
                return true;

            return !string.IsNullOrWhiteSpace(razonSocial)
                && string.Equals(Normalizar(escrito), Normalizar(razonSocial), StringComparison.OrdinalIgnoreCase);
        }

        // Motivos por los que hoy NO se puede borrar (lista vacia = se puede). idEmpresaSesion = empresa con
        // la que esta conectado el superadministrador.
        public static List<string> MotivosBloqueo(EstadoEmpresa empresa, int idEmpresaSesion, DateTime ahoraUtc, int horasValidezCopia)
        {
            var motivos = new List<string>();
            if (empresa == null || empresa.IdEmpresa <= 0)
            {
                motivos.Add("La empresa no existe.");
                return motivos;
            }

            if (empresa.IdEmpresa == idEmpresaSesion)
                motivos.Add("Es la empresa con la que estás conectado.");
            if (empresa.EmpresaPropia)
                motivos.Add("Es la empresa propia de la plataforma.");

            // Una empresa demo solo facturo en homologacion: se borra directo. Una real, recien desactivada y
            // con copia reciente de sus datos (comprobantes que la ley obliga a guardar).
            if (!empresa.EsDemo)
            {
                if (empresa.Activa)
                    motivos.Add("No es una empresa demo y está activa: primero desactivala desde Editar.");
                if (!CopiaVigente(empresa.UltimaCopiaUtc, ahoraUtc, horasValidezCopia))
                    motivos.Add("No es una empresa demo: primero bajá la copia de sus datos (vale " + horasValidezCopia + " horas).");
            }

            return motivos;
        }

        public static bool CopiaVigente(DateTime? ultimaCopiaUtc, DateTime ahoraUtc, int horasValidezCopia)
        {
            return ultimaCopiaUtc.HasValue
                && ultimaCopiaUtc.Value <= ahoraUtc.AddMinutes(1)  // tolera relojes apenas desfasados
                && ahoraUtc - ultimaCopiaUtc.Value <= TimeSpan.FromHours(Math.Max(horasValidezCopia, 0));
        }

        private static string Normalizar(string texto)
        {
            return string.Join(" ", texto.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
