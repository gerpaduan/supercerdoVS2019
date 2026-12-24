using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Negocio
{
    // Autorizacion de OTRO usuario para guardar un registro (Elaborados, Stock, Movimientos, Compras) cuando el operador
    // no tiene permiso para esa fecha (2026-12-12, ver docs/DECISIONS.md "Autorizacion de otro usuario al guardar").
    // Vale para UNA sola accion sobre UN registro: se consume al guardar (Consumir) y se revoca al salir de la pantalla
    // (Revocar). Logica pura sobre un string que el controller guarda en ISession, sin HttpContext ni reloj global, para
    // probarla en Negocio.Tests (mismo patron que AutorizacionesProvisoriasPos).
    //
    // Clave de cada autorizacion: (modulo, accion, registro, operador, fecha del registro). La fecha evita que lo que se
    // autorizo para una fecha se use para otra mas vieja. Guarda solo ids y el vencimiento, nunca al usuario.
    // Formato: "modulo,accion,idRegistro,idOperador,fechaYyyyMMdd,idAutorizador,idAuditoria,expiraTicksUtc;..."
    public static class AutorizacionesRegistro
    {
        public const string ModuloElaborados = "Elaborados";
        public const string ModuloStock = "Stock";
        public const string ModuloMovimientos = "Movimientos";
        public const string ModuloCompras = "Compras";

        public const string AccionAlta = "Alta";
        public const string AccionModificacion = "Modificacion";
        public const string AccionAnulacion = "Anulacion";
        // No guarda nada: habilita ver lo que falta o sobra en un control de stock (2026-12-24 (c)). Solo Stock y solo Postgres.
        public const string AccionVerDiferencia = "VerDiferencia";

        private const char SeparadorEntradas = ';';
        private const char SeparadorCampos = ',';
        private const string FormatoFecha = "yyyyMMdd";

        public static bool EsModuloValido(string modulo) =>
            modulo == ModuloElaborados || modulo == ModuloStock || modulo == ModuloMovimientos || modulo == ModuloCompras;

        public static bool EsAccionValida(string accion) =>
            accion == AccionAlta || accion == AccionModificacion || accion == AccionAnulacion || accion == AccionVerDiferencia;

        public sealed class Autorizacion
        {
            public string Modulo;
            public string Accion;
            public int IdRegistro;
            public int IdOperador;
            public DateTime Fecha;
            public int IdAutorizador;
            public int IdAuditoria;
            public long ExpiraTicksUtc;
        }

        // Agrega (o renueva) la autorizacion. No toca las de otros registros. Las ya vencidas se descartan.
        public static string Registrar(string estado, string modulo, string accion, int idRegistro, int idOperador,
            DateTime fecha, int idAutorizador, int idAuditoria, DateTime ahoraUtc, TimeSpan duracion)
        {
            if (!EsModuloValido(modulo) || !EsAccionValida(accion))
                throw new ArgumentException("Modulo o accion invalida.");
            if (idOperador <= 0 || idAutorizador <= 0)
                throw new ArgumentException("Operador o autorizante invalido.");

            var entradas = Parsear(estado, ahoraUtc);
            entradas.RemoveAll(e => Coincide(e, modulo, accion, idRegistro, idOperador, fecha));
            entradas.Add(new Autorizacion
            {
                Modulo = modulo,
                Accion = accion,
                IdRegistro = idRegistro,
                IdOperador = idOperador,
                Fecha = fecha.Date,
                IdAutorizador = idAutorizador,
                IdAuditoria = idAuditoria,
                ExpiraTicksUtc = ahoraUtc.Add(duracion).Ticks
            });
            return Serializar(entradas);
        }

        // La autorizacion vigente para esa accion exacta, o null.
        public static Autorizacion Vigente(string estado, string modulo, string accion, int idRegistro, int idOperador,
            DateTime fecha, DateTime ahoraUtc)
        {
            return Parsear(estado, ahoraUtc).FirstOrDefault(e => Coincide(e, modulo, accion, idRegistro, idOperador, fecha));
        }

        // Se llama cuando el guardado salio bien: la autorizacion no vuelve a servir.
        public static string Consumir(string estado, string modulo, string accion, int idRegistro, int idOperador,
            DateTime fecha, DateTime ahoraUtc)
        {
            var entradas = Parsear(estado, ahoraUtc);
            entradas.RemoveAll(e => Coincide(e, modulo, accion, idRegistro, idOperador, fecha));
            return Serializar(entradas);
        }

        // Al salir de la pantalla: quita las autorizaciones de ese modulo sobre ese registro (cualquier accion y fecha).
        public static string Revocar(string estado, string modulo, int idRegistro, DateTime ahoraUtc)
        {
            var entradas = Parsear(estado, ahoraUtc);
            entradas.RemoveAll(e => e.Modulo == modulo && e.IdRegistro == idRegistro);
            return Serializar(entradas);
        }

        private static bool Coincide(Autorizacion e, string modulo, string accion, int idRegistro, int idOperador, DateTime fecha) =>
            e.Modulo == modulo && e.Accion == accion && e.IdRegistro == idRegistro
            && e.IdOperador == idOperador && e.Fecha == fecha.Date;

        // Estado corrupto o manipulado: se ignora la entrada mala (nunca se asume una autorizacion). Las vencidas salen.
        private static List<Autorizacion> Parsear(string estado, DateTime ahoraUtc)
        {
            var vigentes = new List<Autorizacion>();
            if (string.IsNullOrEmpty(estado)) return vigentes;

            foreach (var texto in estado.Split(SeparadorEntradas))
            {
                var partes = texto.Split(SeparadorCampos);
                if (partes.Length != 8) continue;

                if (!EsModuloValido(partes[0]) || !EsAccionValida(partes[1])) continue;
                if (!int.TryParse(partes[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idRegistro)) continue;
                if (!int.TryParse(partes[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idOperador)) continue;
                if (!DateTime.TryParseExact(partes[4], FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)) continue;
                if (!int.TryParse(partes[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idAutorizador)) continue;
                if (!int.TryParse(partes[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idAuditoria)) continue;
                if (!long.TryParse(partes[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out long expira)) continue;
                if (idOperador <= 0 || idAutorizador <= 0 || expira <= ahoraUtc.Ticks) continue;

                vigentes.Add(new Autorizacion
                {
                    Modulo = partes[0], Accion = partes[1], IdRegistro = idRegistro, IdOperador = idOperador, Fecha = fecha,
                    IdAutorizador = idAutorizador, IdAuditoria = idAuditoria, ExpiraTicksUtc = expira
                });
            }
            return vigentes;
        }

        private static string Serializar(List<Autorizacion> entradas)
        {
            var inv = CultureInfo.InvariantCulture;
            return string.Join(SeparadorEntradas.ToString(), entradas.Select(e => string.Join(SeparadorCampos.ToString(),
                e.Modulo, e.Accion, e.IdRegistro.ToString(inv), e.IdOperador.ToString(inv), e.Fecha.ToString(FormatoFecha, inv),
                e.IdAutorizador.ToString(inv), e.IdAuditoria.ToString(inv), e.ExpiraTicksUtc.ToString(inv))));
        }
    }
}
