using System.Collections.Generic;

namespace Contratos
{
    // Points, sucursales de Mercado Pago y cobros (mp_points, mp_tiendas, mp_cobros). Mercado Pago Point por titular,
    // etapa 2 (2026-12-15) -- ver docs/03-modulos/mercadopago-point.md. Implementacion: DatosPostgres/MpPointPg.cs.
    // Todo con RLS por la empresa de la sesion.
    public interface IMpPointRepository
    {
        List<Entidades.MpPoint> ListarPorTitular(int idTitular);
        // Todos los Points de la empresa (de todos los titulares): para detectar un aparato ya cargado en otro titular.
        List<Entidades.MpPoint> Listar();
        Entidades.MpPoint Obtener(int id);
        // Point de la empresa con ese id de terminal (de cualquier titular) o null.
        Entidades.MpPoint ObtenerPorTerminal(string terminalIdMp);
        int Crear(Entidades.MpPoint point);
        // Guarda todos los campos editables (alias, sucursal, activo, terminal, modo, ids de MP, ultima prueba).
        void Actualizar(Entidades.MpPoint point);
        void Eliminar(int id);
        // true si el Point tiene cobros (de cualquier modo): no se borra, se desactiva.
        bool TieneCobros(int idPoint);

        List<Entidades.MpTienda> ListarTiendas(int idTitular);
        Entidades.MpTienda ObtenerTienda(int idTitular, int idSucursal);
        int CrearTienda(Entidades.MpTienda tienda);
    }

    public interface IMpCobroRepository
    {
        // Inserta el cobro y le pone external_reference = cs-{idempresa}-{id}. Devuelve false (sin insertar) si el Point
        // ya tiene una orden abierta (indice unico parcial ux_mp_cobros_point_abierto).
        bool TryCrear(Entidades.MpCobro cobro, out int idCobro);
        Entidades.MpCobro Obtener(int idCobro);
        Entidades.MpCobro ObtenerAbiertoDePoint(int idPoint);
        void GuardarOrden(int idCobro, string mpOrderId);
        // true si el cobro paso alguna vez por ese estado (auditoria mp_cobros_eventos).
        bool PasoPorEstado(int idCobro, string estado);
        // Aplica el cambio y deja la fila de auditoria en la misma transaccion.
        void Cambiar(int idCobro, Entidades.MpCobroCambio cambio);

        // ---- Etapa 3: cobro desde el POS ----

        // Igual que Cambiar, pero solo si el cobro esta en alguno de los estados "desde" (bloqueando la fila). Devuelve
        // false si ya habia cambiado (otro camino -- aviso, consulta, boton -- llego primero).
        bool CambiarSiEstado(int idCobro, string[] desde, Entidades.MpCobroCambio cambio);
        // Ultimo cobro integrado de ese carrito (doble clic en Cobrar: devuelve el existente en vez de crear otro).
        Entidades.MpCobro ObtenerPorClientId(string clientIdVenta);
        Entidades.MpCobro ObtenerPorVenta(int idVenta);
        // Ata la venta creada al cobro (solo si todavia no tenia una). false = ya tenia venta. cajaCerrada: la venta se
        // creo con la caja del vendedor ya cerrada (queda marcada para la conciliacion).
        bool AsignarVenta(int idCobro, int idVenta, string origen, int? idUsuario, bool cajaCerrada);
        // Guarda (o limpia, con null) el motivo por el que no se pudo crear la venta, con su fila de auditoria.
        void GuardarErrorVenta(int idCobro, string error, string origen);
        void MarcarRecogido(int idCobro);
        // Anota que se consulto a Mercado Pago sin cambio de estado (sin fila de auditoria).
        void RegistrarConsulta(int idCobro);
        // Aprobados con venta que el POS todavia no levanto, de esta PC (o de este usuario si la PC no esta autorizada).
        System.Collections.Generic.List<Entidades.MpCobro> ListarSinRecoger(int idSucursal, int? idDispositivo, int idUsuario);
        // Cobros integrados abiertos (o aprobados sin venta) que no se consultaron a Mercado Pago desde "antesDeUtc".
        System.Collections.Generic.List<Entidades.MpCobro> ListarParaConsultar(System.DateTime antesDeUtc, int maximo);
        // Factura emitida para la venta de un cobro: guarda el titular y audita si no es el que cobro.
        void RegistrarTitularFactura(int idVenta, int idTitular, int? idUsuario);
        // Pantalla "Cobros Mercado Pago": por rango de fechas (UTC) y, opcional, sucursal/estado.
        System.Collections.Generic.List<Entidades.MpCobro> Listar(System.DateTime desdeUtc, System.DateTime hastaUtc, int? idSucursal, string estado);
        System.Collections.Generic.List<MpCobroEventoFila> ListarEventos(int idCobro);
        // Conciliacion: cobros (integrados aprobados y manuales) de un titular en el rango.
        System.Collections.Generic.List<Entidades.MpCobro> ListarParaConciliar(int idTitular, System.DateTime desdeUtc, System.DateTime hastaUtc);
        // false si ese pago ya concilia otro cobro (indice unico).
        bool MarcarConciliado(int idCobro, string resultado, string paymentIdMp);
    }

    // Fila de la auditoria de un cobro, para mostrar.
    public class MpCobroEventoFila
    {
        public System.DateTime FechaUtc { get; set; }
        public string Origen { get; set; }
        public int? IdUsuario { get; set; }
        public string EstadoAnterior { get; set; }
        public string EstadoNuevo { get; set; }
        public string Detalle { get; set; }
    }

    // Configuracion de Points en el POS (Postgres): opcion por sucursal, PC autorizada y ultimo Point usado.
    public interface IMpPosConfigRepository
    {
        bool PermiteOtrosTitulares(int idSucursal);
        void GuardarPermiteOtrosTitulares(int idSucursal, bool permite);
        Entidades.MpDispositivoConfig ObtenerDispositivo(int idDispositivo);
        System.Collections.Generic.List<Entidades.MpDispositivoConfig> ListarDispositivos();
        void GuardarDispositivo(int idDispositivo, int? idSucursal, int? idPointPredeterminado);
        int? UltimoPoint(int idDispositivo, int idTitular);
        void GuardarUltimoPoint(int idDispositivo, int idTitular, int idPoint);
    }

    // Avisos de Mercado Pago (sin empresa: la tabla no tiene RLS).
    public interface IMpWebhookEventoRepository
    {
        // false si ese x-request-id ya estaba (aviso repetido: no se procesa dos veces).
        bool Registrar(Entidades.MpWebhookEvento evento);
        System.Collections.Generic.List<Entidades.MpWebhookEvento> ListarPendientes(int maximo, int maxIntentos);
        void MarcarProcesado(long id);
        void MarcarError(long id, string error);
    }

    // Diferencias de la conciliacion diaria.
    public interface IMpConciliacionRepository
    {
        // Reemplaza las diferencias de ese titular y dia (conserva las ya marcadas como revisadas).
        void Reemplazar(int idTitular, System.DateTime fecha, System.Collections.Generic.List<Entidades.MpConciliacionItem> items);
        System.Collections.Generic.List<Entidades.MpConciliacionItem> Listar(System.DateTime desde, System.DateTime hasta, bool incluirRevisados);
        void MarcarRevisado(long id, int idUsuario);
    }
}
