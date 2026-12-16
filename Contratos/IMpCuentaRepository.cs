using System;
using System.Collections.Generic;

namespace Contratos
{
    // Cuentas de Mercado Pago por titular (mp_cuentas). Mercado Pago Point por titular, 2026-12-15 -- ver
    // docs/03-modulos/mercadopago-point.md. Implementacion: DatosPostgres/MpCuentaPg.cs (solo Postgres).
    //
    // Repositorio "de empresa": todas las operaciones corren con RLS por idempresa (tenant de la sesion).
    public interface IMpCuentaRepository
    {
        // null si el titular nunca inicio una conexion.
        Entidades.MpCuenta Obtener(int idTitular);
        List<Entidades.MpCuenta> Listar();

        // Inicia (o reinicia) el flujo OAuth: guarda state + verifier cifrado con su vencimiento. Crea la fila si no existe
        // (estado sin_conectar). No toca los tokens de una conexion anterior: reconectar no deja al titular sin cobrar
        // hasta que la nueva autorizacion termine bien.
        void GuardarInicioConexion(int idTitular, string state, string verifierCifrado, DateTime venceUtc);

        // Consume el state de un solo uso: si existe, lo BORRA (junto con el verifier) y devuelve la cuenta con los
        // valores que tenia (incluido OAuthVenceUtc, para que el que llama decida si ya vencio). null si no existe:
        // state inventado, ya usado o de otra empresa (RLS).
        Entidades.MpCuenta ConsumirState(string state);

        // Conexion terminada bien: guarda tokens y deja la cuenta conectada, sin errores pendientes.
        void GuardarConexion(int idTitular, Entidades.MpTokensCifrados tokens, int idUsuario);
        void GuardarNombreCuenta(int idTitular, string nombre);
        // Asistente (etapa 4): guarda el paso alcanzado si es mayor que el guardado (volver atras no lo baja). Crea la
        // fila sin conectar si el titular todavia no tiene cuenta.
        void GuardarPasoAsistente(int idTitular, int paso);

        // Borra los tokens y deja la cuenta sin conectar (no borra la fila: los Points y cobros la siguen referenciando).
        void Desconectar(int idTitular);

        // Abre una transaccion con la fila de la cuenta bloqueada (SELECT ... FOR UPDATE) para renovar el token: el
        // refresh token de Mercado Pago rota en cada renovacion, asi que dos renovaciones simultaneas no pueden pisarse.
        // null si la cuenta no existe.
        IMpCuentaBloqueo Bloquear(int idTitular);
    }

    // Repositorio del job diario de renovacion: cruza TODAS las empresas con el rol restringido carnisys_mp_tokens_job
    // (solo SELECT/UPDATE sobre mp_cuentas; migracion 20261215d).
    public interface IMpCuentaJobRepository
    {
        // Cuentas conectadas (o en error transitorio) con tokens cuyo access token vence antes de limiteUtc y que no
        // tienen un reintento programado para despues de ahoraUtc.
        List<Entidades.MpCuenta> ListarParaRenovar(DateTime limiteUtc, DateTime ahoraUtc);
        IMpCuentaBloqueo Bloquear(int idTitular);
        // Cuentas conectadas de TODAS las empresas (solo idempresa, idtitular, mpuserid y estado: sin tokens). La usan
        // los trabajos en segundo plano del cobro (consulta de respaldo y conciliacion), que despues abren cada empresa
        // con su tenant.
        List<Entidades.MpCuenta> ListarConectadas();
    }

    // Fila de mp_cuentas bloqueada dentro de una transaccion abierta. Lo que se guarda queda firme recien con Confirmar();
    // Dispose sin Confirmar hace rollback (y suelta el bloqueo).
    public interface IMpCuentaBloqueo : IDisposable
    {
        Entidades.MpCuenta Cuenta { get; }
        void GuardarRenovacion(Entidades.MpTokensCifrados tokens);
        // estado: conectada (error que no invalida la cuenta), error o vencida.
        void RegistrarError(string estado, string mensaje, DateTime? proximoReintentoUtc);
        void Confirmar();
    }
}
