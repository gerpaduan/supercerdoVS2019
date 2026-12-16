// Reglas del asistente "Cobros con tarjeta paso a paso" (Mercado Pago Point por titular, etapa 4, 2026-12-16). Logica
// pura, con tests (MercadoPagoAsistenteTests): en que paso se retoma y hasta donde se puede avanzar, calculado desde el
// estado real de la cuenta, los Points y las PCs, mas el ultimo paso alcanzado (mp_cuentas.asistentepaso).
// Pantallas: MercadoPagoAsistenteController. Detalle en docs/03-modulos/mercadopago-point.md (seccion "Asistente").
namespace WebCore.Services.MercadoPago
{
    // Pasos del asistente, en orden. El numero es el que se ve en la barra de progreso y el que se guarda.
    public enum MpPasoAsistente
    {
        Titular = 1,
        AntesDeEmpezar = 2,
        Conectar = 3,
        Points = 4,
        DejarListos = 5,
        Prueba = 6,
        PorCaja = 7,
        Resumen = 8
    }

    // Lo que hay hoy para un titular (lo arma el controller desde la base).
    public sealed class MpAsistenteEstado
    {
        // La cuenta tiene tokens y no esta vencida: se puede hablar con Mercado Pago.
        public bool Conectada { get; init; }
        // Points del titular ya atados a un aparato (tienen terminal).
        public int PointsVinculados { get; init; }
        // Points activos y en modo PDV: reciben el monto de las ventas.
        public int PointsListos { get; init; }
        // Algun Point del titular tuvo una prueba de $1 correcta.
        public bool PruebaCorrecta { get; init; }
        // Hay PCs autorizadas en la empresa (si no hay, el paso "por caja" no tiene nada para hacer).
        public bool HayPcs { get; init; }
        // Alguna PC tiene de predeterminado un Point de este titular.
        public bool AlgunaPcConPoint { get; init; }
        // Ultimo paso alcanzado con "Siguiente" o "Saltear" (mp_cuentas.asistentepaso; 0 = nunca se abrio).
        public int PasoAlcanzado { get; init; }
    }

    public static class MpAsistente
    {
        public const int PrimerPaso = (int)MpPasoAsistente.Titular;
        public const int UltimoPaso = (int)MpPasoAsistente.Resumen;

        // Nombre corto de cada paso para la barra de progreso (sin terminos tecnicos).
        public static string Nombre(MpPasoAsistente paso) => paso switch
        {
            MpPasoAsistente.Titular => "Titular",
            MpPasoAsistente.AntesDeEmpezar => "Antes de empezar",
            MpPasoAsistente.Conectar => "Conectar",
            MpPasoAsistente.Points => "Points",
            MpPasoAsistente.DejarListos => "Dejarlos listos",
            MpPasoAsistente.Prueba => "Prueba de $1",
            MpPasoAsistente.PorCaja => "Point de cada PC",
            _ => "Resumen"
        };

        // Paso en el que se retoma al abrir el asistente de un titular: el primero que falta.
        // - Conectar, tener un Point vinculado y dejarlo listo son obligatorios (sin eso no se cobra).
        // - "Antes de empezar" solo se muestra si la cuenta todavia no esta conectada y nunca se paso por ahi.
        // - La prueba y el Point de cada PC se pueden saltear: si ya se pasaron (PasoAlcanzado mayor) no se vuelve a ellos.
        public static MpPasoAsistente PasoParaRetomar(MpAsistenteEstado e)
        {
            if (!e.Conectada)
                return e.PasoAlcanzado > (int)MpPasoAsistente.AntesDeEmpezar ? MpPasoAsistente.Conectar : MpPasoAsistente.AntesDeEmpezar;
            if (e.PointsVinculados == 0) return MpPasoAsistente.Points;
            if (e.PointsListos == 0) return MpPasoAsistente.DejarListos;
            if (!e.PruebaCorrecta && e.PasoAlcanzado <= (int)MpPasoAsistente.Prueba) return MpPasoAsistente.Prueba;
            if (e.HayPcs && !e.AlgunaPcConPoint && e.PasoAlcanzado <= (int)MpPasoAsistente.PorCaja) return MpPasoAsistente.PorCaja;
            return MpPasoAsistente.Resumen;
        }

        // Paso mas lejano al que se puede ir hoy: no se pasa de un paso obligatorio sin cumplir.
        public static MpPasoAsistente PasoMaximo(MpAsistenteEstado e)
        {
            if (!e.Conectada) return MpPasoAsistente.Conectar;
            if (e.PointsVinculados == 0) return MpPasoAsistente.Points;
            if (e.PointsListos == 0) return MpPasoAsistente.DejarListos;
            return MpPasoAsistente.Resumen;
        }

        // Paso a mostrar cuando se pide uno por numero (enlace, Atras/Siguiente): dentro de 2..maximo. El paso 1 (elegir
        // titular) es otra pantalla. Un numero fuera de rango o mas alla del maximo lleva al maximo permitido.
        public static MpPasoAsistente PasoAMostrar(int pedido, MpAsistenteEstado e)
        {
            int maximo = (int)PasoMaximo(e);
            if (pedido < (int)MpPasoAsistente.AntesDeEmpezar) return MpPasoAsistente.AntesDeEmpezar;
            return (MpPasoAsistente)Math.Min(pedido, maximo);
        }

        // Se puede tocar "Siguiente" en este paso (los obligatorios piden estar cumplidos).
        public static bool PuedeSeguir(MpPasoAsistente paso, MpAsistenteEstado e) => paso switch
        {
            MpPasoAsistente.Conectar => e.Conectada,
            MpPasoAsistente.Points => e.PointsVinculados > 0,
            MpPasoAsistente.DejarListos => e.PointsListos > 0,
            MpPasoAsistente.Resumen => false,
            _ => true
        };

        // El paso esta hecho (tilde verde en la barra). Los informativos cuentan como hechos al pasarlos.
        public static bool Hecho(MpPasoAsistente paso, MpAsistenteEstado e) => paso switch
        {
            MpPasoAsistente.Titular => true,
            MpPasoAsistente.AntesDeEmpezar => e.Conectada || e.PasoAlcanzado > (int)paso,
            MpPasoAsistente.Conectar => e.Conectada,
            MpPasoAsistente.Points => e.PointsVinculados > 0,
            MpPasoAsistente.DejarListos => e.PointsListos > 0,
            MpPasoAsistente.Prueba => e.PruebaCorrecta,
            MpPasoAsistente.PorCaja => e.AlgunaPcConPoint,
            _ => false
        };

        // El asistente se ofrece de entrada en "Cobros con tarjeta" solo la primera vez: ningun titular de la empresa
        // conectado ni con el asistente empezado.
        public static bool OfrecerAlEntrar(IEnumerable<Entidades.MpCuenta> cuentas) =>
            !cuentas.Any(c => c.AsistentePaso > 0 || c.TieneTokens);
    }
}
