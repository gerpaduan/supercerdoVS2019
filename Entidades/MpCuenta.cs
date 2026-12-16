using System;

namespace Entidades
{
    // Cuenta de Mercado Pago de un titular de facturacion (tabla mp_cuentas, una por titular). Mercado Pago Point por
    // titular, 2026-12-15 -- detalle en docs/03-modulos/mercadopago-point.md.
    //
    // Los tokens viajan SIEMPRE cifrados entre la base y la app (AES-256-GCM con la clave de la variable de entorno
    // MERCADOPAGO_TOKEN_KEY, ver WebCore/Services/MercadoPago/MpTokenCipher.cs): esta entidad solo transporta el texto
    // cifrado; el token en claro vive unicamente en memoria, en el momento de llamar a la API.
    public class MpCuenta
    {
        // Estados de la conexion (CHECK ck_mp_cuentas_estado).
        public const string EstadoSinConectar = "sin_conectar";
        public const string EstadoConectada = "conectada";
        // La autorizacion ya no sirve (invalid_grant: vencida, revocada o el vendedor la quito): hay que reconectar.
        public const string EstadoVencida = "vencida";
        // Error que no es de autorizacion (ej. Mercado Pago caido al renovar): se reintenta, la cuenta puede seguir usable.
        public const string EstadoError = "error";

        public int IdTitular { get; set; }
        public int IdEmpresa { get; set; }
        public string Estado { get; set; } = EstadoSinConectar;

        public string MpUserId { get; set; }
        public string NombreCuenta { get; set; }
        public string AccessTokenCifrado { get; set; }
        public string RefreshTokenCifrado { get; set; }
        public DateTime? TokenExpiraUtc { get; set; }
        public string Scope { get; set; }
        public bool? LiveMode { get; set; }
        public DateTime? UltimaRenovacionUtc { get; set; }

        public string UltimoError { get; set; }
        public DateTime? UltimoErrorUtc { get; set; }
        public DateTime? ProximoReintentoUtc { get; set; }

        // Flujo de conexion en curso: state anti-CSRF + PKCE verifier (cifrado). Vencen a los 10 min y se borran al usarse.
        public string OAuthState { get; set; }
        public string OAuthVerifierCifrado { get; set; }
        public DateTime? OAuthVenceUtc { get; set; }

        public int? IdUsuarioConexion { get; set; }
        public DateTime? ConectadaUtc { get; set; }
        public int AsistentePaso { get; set; }
        public DateTime CreadoUtc { get; set; }
        public DateTime ActualizadoUtc { get; set; }

        // true si hay tokens guardados (aunque esten por vencer); el estado dice si siguen sirviendo.
        public bool TieneTokens => !string.IsNullOrEmpty(AccessTokenCifrado) && !string.IsNullOrEmpty(RefreshTokenCifrado);

        // Mercado Pago solo renueva el token si la autorizacion incluye offline_access (doc oficial "Renovar access token").
        public bool PermiteRenovar => !string.IsNullOrEmpty(Scope)
            && (" " + Scope.Replace(',', ' ') + " ").IndexOf(" offline_access ", StringComparison.Ordinal) >= 0;
    }

    // Datos que devuelve el OAuth de Mercado Pago (canje del codigo o renovacion), ya con los tokens cifrados.
    public class MpTokensCifrados
    {
        public string AccessTokenCifrado { get; set; }
        public string RefreshTokenCifrado { get; set; }
        public DateTime ExpiraUtc { get; set; }
        public string Scope { get; set; }
        public string MpUserId { get; set; }
        public bool? LiveMode { get; set; }
    }
}
