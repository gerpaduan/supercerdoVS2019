using System;
using System.Globalization;

namespace Contratos
{
    // El registro cambio (o se elimino) entre que se abrio la pantalla y se quiso guardar: no se grabo nada. El mensaje ya esta
    // redactado para el usuario. Ver Entidades/VersionEdicion.cs y docs/DECISIONS.md (2026-12-24 (e)).
    public class ConflictoEdicionException : Exception
    {
        public ConflictoEdicionException(string mensaje) : base(mensaje) { }

        // registro: como se nombra en la frase, en minuscula ("este producto", "esta compra"). usuario vacio = no se sabe quien fue.
        public static ConflictoEdicionException Modificado(string registro, string usuario, DateTime? fecha)
        {
            string cuando = fecha.HasValue
                ? " el " + fecha.Value.ToString("dd/MM/yyyy 'a las' HH:mm", CultureInfo.InvariantCulture)
                : "";
            string quien = string.IsNullOrWhiteSpace(usuario)
                ? "Alguien modificó " + registro + cuando
                : usuario.Trim() + " modificó " + registro + cuando;

            return new ConflictoEdicionException(quien + ", mientras tenías abierta esta pantalla. No se guardó nada, para no pisar esos cambios. "
                + "Volvé a abrir el registro para ver los datos actuales y cargar los tuyos.");
        }

        public static ConflictoEdicionException Eliminado(string registro)
        {
            return new ConflictoEdicionException("No se guardó nada: otro usuario eliminó " + registro + " mientras tenías abierta esta pantalla.");
        }
    }
}
