using System;
using Utilidades;

namespace WebCore.Infrastructure
{
    // Port de Web/Infrastructure/NegocioFactory.cs -- ver docs/DECISIONS.md, entrada 2026-09-04
    // "WebCore hibrido SQL Server/Postgres". Punto unico donde se decide, para cada clase Negocio,
    // si instanciarla contra SQL Server (de siempre) o contra Postgres, segun el appSetting
    // "DataEngine" de WebCore/App.config ("SqlServer" default, o "Postgres") -- exactamente el
    // mismo mecanismo que ya usa Web/ clasico, replicado sin reinventar nada.
    //
    // GAP DE PROCESO CORREGIDO 2026-09-04: WebCore instanciaba Negocio.* directo (siempre SQL
    // Server) en cada controller desde el spike inicial. El propio Claude ya habia detectado esto
    // el 2026-09-01 (ver docs/DECISIONS.md, entrada de esa fecha: "Nota para cuando se implemente
    // el NegocioFactory real de WebCore") pero nunca lo escalo como pregunta ni lo agrego a
    // gaps.md, pese a que la finalidad del programa (segun el usuario, confirmado 2026-09-04) es
    // que la plataforma completa -- WebCore incluido -- sea hibrida SQL Server/Postgres, con
    // Postgres como objetivo final para independizarse de licencias de Microsoft. Se corrige
    // portando este factory y reemplazando cada "new Negocio.X(...)" de los controllers por
    // "NegocioFactory.CrearX(...)".
    //
    // Vive en WebCore/Infrastructure (no dentro de Negocio/*.cs), mismo motivo que el original:
    // Negocio.dll y WinForms (Presentacion/) quedan con cero dependencia nueva de
    // DatosPostgres.dll -- WinForms nunca puede terminar en modo Postgres por accidente.
    //
    public static class NegocioFactory
    {
        // Publico (antes privado) para que los controllers puedan gatear features que todavia
        // no tienen implementacion Postgres real (ej. la seccion "Jerarquia por sucursal" de
        // Productos/AddOrEdit.cshtml, ver docs/DECISIONS.md 2026-09-17) sin duplicar esta lectura
        // del appSetting en cada controller.
        public static bool UsarPostgres =>
            string.Equals(System.Configuration.ConfigurationManager.AppSettings["DataEngine"], "Postgres", StringComparison.OrdinalIgnoreCase);

        private static string PgConnString =>
            System.Configuration.ConfigurationManager.ConnectionStrings["ConexionPostgresPiloto"].ConnectionString;

        // Portado 2026-09-05 (ver docs/DECISIONS.md "Postgres es la base oficial y unica"): gap
        // encontrado en la auditoria de paridad con Playwright -- SystemAdministrationController
        // instanciaba WebCore.Helpers.SystemAdministrationRepository directo (siempre SQL Server),
        // el unico controller que no seguia este switch todavia.
        public static WebCore.Helpers.ISystemAdministrationRepository CrearSystemAdministrationRepository()
        {
            if (!UsarPostgres) return new WebCore.Helpers.SystemAdministrationRepository();

            return new WebCore.Helpers.SystemAdministrationRepositoryPg(PgConnString);
        }

        // Borrado completo de empresas (2026-12-18, ver docs/03-modulos/administracion-sistema.md "Borrado de
        // empresas"): solo existe en Postgres (usa funciones de la base). null con SQL Server: la pantalla avisa.
        public static DatosPostgres.BorradoEmpresaPg CrearBorradoEmpresa()
        {
            return UsarPostgres ? new DatosPostgres.BorradoEmpresaPg(PgConnString) : null;
        }

        public static Negocio.CatalogoGlobalProducto CrearCatalogoGlobalProducto(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.CatalogoGlobalProducto(empresa, param);

            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var repo = new DatosPostgres.CatalogoGlobalProductoPg(PgConnString, empresa.IdEmpresa, personaRepo);
            return new Negocio.CatalogoGlobalProducto(repo);
        }

        public static Negocio.CierreCaja CrearCierreCaja(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.CierreCaja(empresa, param);

            var repo = new DatosPostgres.CierreCajaPg(PgConnString, empresa.IdEmpresa);
            var sucursalRepo = new DatosPostgres.SucursalPg(PgConnString, empresa.IdEmpresa);
            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            var ventaRepo = new DatosPostgres.VentaPg(PgConnString, empresa.IdEmpresa, personaRepo, sucursalRepo, corteRepo);
            var ventaN = new Negocio.Venta(ventaRepo, empresa, param);
            return new Negocio.CierreCaja(repo, empresa, param, ventaN: ventaN, sucursalRepositorio: sucursalRepo, usuarioN: CrearUsuario(empresa, param));
        }

        public static Negocio.Compra CrearCompra(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.Compra(empresa, param);

            var repo = new DatosPostgres.CompraPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Compra(
                repo, empresa, param,
                corteN: CrearCorte(empresa, param),
                sucursalN: CrearSucursal(empresa, param),
                usuarioN: CrearUsuario(empresa, param),
                cierreCajaN: CrearCierreCaja(empresa, param),
                personaN: CrearPersona(empresa, param),
                ctaCteN: CrearCuentaCorriente(empresa, param));
        }

        public static Negocio.Corte CrearCorte(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.Corte(empresa, param);

            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            var puntoStockRepo = new DatosPostgres.CortePuntoStockSucursalPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Corte(corteRepo, empresa, param, puntoStockRepo);
        }

        // "Qué pedir" (2026-10-13, ver docs/DECISIONS.md). Solo Postgres: la actividad (ventas + elaboración por producto)
        // y el proveedor habitual se leen con consultas nuevas de CortePg que no existen en SQL Server -- decisión
        // 2026-09-05 (Postgres es la base oficial y única). Los controllers lo tratan como "pantalla no disponible".
        public static Negocio.ReposicionStock CrearReposicionStock(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("Qué pedir solo está disponible con DataEngine=Postgres.");

            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            var puntoStockRepo = new DatosPostgres.CortePuntoStockSucursalPg(PgConnString, empresa.IdEmpresa);
            var corteN = new Negocio.Corte(corteRepo, empresa, param, puntoStockRepo);
            return new Negocio.ReposicionStock(corteN, corteRepo, new Negocio.CortePuntoStockSucursal(puntoStockRepo));
        }

        // "¿Con qué código se vendió el faltante?" (2026-12-07, ver docs/DECISIONS.md). Solo Postgres, mismo criterio que
        // "Qué pedir": las líneas de venta con su producto de stock se leen con consultas nuevas de CortePg.
        public static Negocio.AnalisisFaltante CrearAnalisisFaltante(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El análisis de faltantes solo está disponible con DataEngine=Postgres.");

            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            var puntoStockRepo = new DatosPostgres.CortePuntoStockSucursalPg(PgConnString, empresa.IdEmpresa);
            var corteN = new Negocio.Corte(corteRepo, empresa, param, puntoStockRepo);
            return new Negocio.AnalisisFaltante(corteN, corteRepo, corteRepo);
        }

        // Control de stock provisorio y su ajuste (2026-12-24 (c), ver docs/DECISIONS.md). Solo Postgres.
        public static Negocio.ControlStock CrearControlStock(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El control de stock provisorio solo está disponible con DataEngine=Postgres.");

            return new Negocio.ControlStock(CrearCorte(empresa, param), new DatosPostgres.ControlStockPg(PgConnString, empresa.IdEmpresa));
        }

        // Pedidos de compra armados desde Existencia por sucursales (2026-10-19, ver docs/DECISIONS.md). Solo Postgres: las tablas
        // pedido/pedidolinea/pedidoevento (migracion 20261019) no existen en SQL Server; los controllers lo tratan como "no disponible".
        public static Negocio.Pedido CrearPedido(IEmpresaContext empresa)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El módulo de Pedidos solo está disponible con DataEngine=Postgres.");

            return new Negocio.Pedido(new DatosPostgres.PedidoPg(PgConnString, empresa.IdEmpresa));
        }

        public static Negocio.CortePuntoStockSucursal CrearCortePuntoStockSucursal(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.CortePuntoStockSucursal(empresa, param);

            var repo = new DatosPostgres.CortePuntoStockSucursalPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.CortePuntoStockSucursal(repo);
        }

        // Rama Postgres real agregada 2026-09-17 tras verificar la version SQL Server contra
        // datos reales (ver docs/DECISIONS.md). Mismo patron que CrearCortePuntoStockSucursal.
        public static Negocio.CorteJerarquiaSucursal CrearCorteJerarquiaSucursal(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.CorteJerarquiaSucursal(empresa, param);

            var repo = new DatosPostgres.CorteJerarquiaSucursalPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.CorteJerarquiaSucursal(repo);
        }

        public static Negocio.CuentaCorriente CrearCuentaCorriente(IEmpresaContext empresa, IParametrosContext param = null)
        {
            // CierreCajaFactory: los egresos de caja del cambio de persona / eliminacion de un pago tienen que
            // ir contra el motor activo. Lazy (Func) para no armar el CierreCaja si no hace falta.
            if (!UsarPostgres)
                return new Negocio.CuentaCorriente(empresa, param) { CierreCajaFactory = () => CrearCierreCaja(empresa, param) };

            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var repo = new DatosPostgres.CuentaCorrientePg(PgConnString, empresa.IdEmpresa, personaRepo);
            return new Negocio.CuentaCorriente(repo, empresa, param) { CierreCajaFactory = () => CrearCierreCaja(empresa, param) };
        }

        // Consulta de la auditoria de registros eliminados (Compras, Stock, Movimientos): Postgres o SQL Server segun DataEngine.
        public static Negocio.AuditoriaEliminaciones CrearAuditoriaEliminaciones(IEmpresaContext empresa)
        {
            Contratos.IAuditoriaEliminacionRepository repo = UsarPostgres
                ? (Contratos.IAuditoriaEliminacionRepository)new DatosPostgres.AuditoriaEliminacionPg(PgConnString, empresa.IdEmpresa)
                : new Datos.AuditoriaEliminacionSql(empresa);
            return new Negocio.AuditoriaEliminaciones(repo);
        }

        public static Negocio.BarcodeInterpreter CrearBarcodeInterpreter(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.BarcodeInterpreter(empresa, param);

            var formatoRepo = new DatosPostgres.FormatoCodigoBarrasPg(PgConnString, empresa.IdEmpresa);
            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            return new Negocio.BarcodeInterpreter(formatoRepo, corteRepo);
        }

        public static Negocio.FormatoCodigoBarras CrearFormatoCodigoBarras(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return new Negocio.FormatoCodigoBarras(empresa);

            var repo = new DatosPostgres.FormatoCodigoBarrasPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.FormatoCodigoBarras(repo);
        }

        // Modulo Empleados y Liquidacion de Sueldos (2026-09-29, ver docs/DECISIONS.md): nace
        // Postgres-only, no hay rama SQL Server (a diferencia del resto de esta factory) porque no
        // hay nada legado que portar -- decision explicita del usuario.
        public static Negocio.Empleado CrearEmpleado(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El módulo de Empleados solo está disponible con DataEngine=Postgres.");

            var repo = new DatosPostgres.EmpleadoPg(PgConnString, empresa.IdEmpresa);
            var tarifaGeneralRepo = new DatosPostgres.TarifaGeneralPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Empleado(repo, tarifaGeneralRepo, CrearPersona(empresa, param), CrearUsuario(empresa, param));
        }

        // Titulares fiscales por empresa y por sucursal (2026-10-09, ver docs/DECISIONS.md). Solo Postgres, pero a
        // diferencia de CrearEmpleado NO lanza en SQL Server: VentasController (modal de factura, emision, NC) corre con
        // los dos motores y en SQL Server debe seguir facturando con los datos de la empresa. Devuelve null y quien lo
        // usa lo trata como "sin titulares" (emisor = empresa).
        public static Negocio.TitularFiscal CrearTitularFiscal(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new Negocio.TitularFiscal(new DatosPostgres.TitularFiscalPg(PgConnString, empresa.IdEmpresa));
        }

        // Mercado Pago Point por titular (2026-12-15, ver docs/03-modulos/mercadopago-point.md). Solo Postgres: en SQL Server
        // devuelven null y la seccion "Lectores Point" informa que no esta disponible.
        public static Contratos.IMpCuentaRepository CrearMpCuentaRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.MpCuentaPg(PgConnString, empresa.IdEmpresa);
        }

        // Repositorio del job diario de renovacion: cruza empresas con el rol restringido carnisys_mp_tokens_job.
        public static Contratos.IMpCuentaJobRepository CrearMpCuentaJobRepository()
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.MpCuentaJobPg(PgConnString);
        }

        // Points, sucursales de Mercado Pago y cobros (etapa 2, 2026-12-15). Solo Postgres.
        public static Contratos.IMpPointRepository CrearMpPointRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.MpPointPg(PgConnString, empresa.IdEmpresa);
        }

        public static Contratos.IMpCobroRepository CrearMpCobroRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.MpCobroPg(PgConnString, empresa.IdEmpresa);
        }

        // Mercado Pago Point, etapa 3 (cobro desde el POS). Solo Postgres: en SQL Server devuelven null y el POS no
        // ofrece Points (camino de siempre).
        public static Contratos.IMpPosConfigRepository CrearMpPosConfigRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;
            return new DatosPostgres.MpPosConfigPg(PgConnString, empresa.IdEmpresa);
        }

        public static Contratos.IMpWebhookEventoRepository CrearMpWebhookEventoRepository()
        {
            if (!UsarPostgres) return null;
            return new DatosPostgres.MpWebhookEventoPg(PgConnString);
        }

        public static Contratos.IMpConciliacionRepository CrearMpConciliacionRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;
            return new DatosPostgres.MpConciliacionPg(PgConnString, empresa.IdEmpresa);
        }

        // Comprobantes del proveedor (factura, nota de credito/debito) y titular propio de las compras (2026-11-09, ver
        // docs/DECISIONS.md). Solo Postgres: en SQL Server devuelve null y las pantallas no muestran nada de esto.
        public static Negocio.ComprobanteCompra CrearComprobanteCompra(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            var repo = new DatosPostgres.ComprobanteCompraPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.ComprobanteCompra(repo, CrearTitularFiscal(empresa), empresa.IdEmpresa);
        }

        // Filas crudas para el resumen por titular de la cuenta corriente de un proveedor. Solo Postgres (null en SQL Server).
        public static Contratos.IResumenProveedorRepository CrearResumenProveedor(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.ComprobanteCompraPg(PgConnString, empresa.IdEmpresa);
        }

        public static Negocio.RegistroJornada CrearRegistroJornada(IEmpresaContext empresa)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El módulo de Empleados solo está disponible con DataEngine=Postgres.");

            var repo = new DatosPostgres.RegistroJornadaPg(PgConnString, empresa.IdEmpresa);
            var liquidacionRepo = new DatosPostgres.LiquidacionSueldoPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.RegistroJornada(repo, liquidacionRepo);
        }

        public static Negocio.LiquidacionSueldo CrearLiquidacionSueldo(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El módulo de Empleados solo está disponible con DataEngine=Postgres.");

            var repo = new DatosPostgres.LiquidacionSueldoPg(PgConnString, empresa.IdEmpresa);
            var registroRepo = new DatosPostgres.RegistroJornadaPg(PgConnString, empresa.IdEmpresa);
            var empleadoRepo = new DatosPostgres.EmpleadoPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.LiquidacionSueldo(repo, registroRepo, empleadoRepo, CrearCuentaCorriente(empresa, param));
        }

        public static Negocio.DispositivoSeguro CrearDispositivoSeguro(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return new Negocio.DispositivoSeguro(empresa);

            var repo = new DatosPostgres.DispositivoSeguroPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.DispositivoSeguro(repo);
        }

        // Passkeys (huella): solo existe en Postgres, no hay rama SQL Server. Quien la llame debe
        // haber chequeado antes PasskeySettings.Habilitado (que ya exige UsarPostgres).
        public static Negocio.UsuarioPasskey CrearUsuarioPasskey(IEmpresaContext empresa)
        {
            if (!UsarPostgres)
                throw new InvalidOperationException("El login por huella solo está disponible con DataEngine=Postgres.");

            var repo = new DatosPostgres.UsuarioPasskeyPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.UsuarioPasskey(repo);
        }

        // Ventas en curso del POS: Postgres (VentaBorradorPg) o SQL Server (Datos.VentaBorrador, tablas de
        // Datos/DB-Procedures/20260923-Create_Borradores.sql). En SQL Server las notificaciones al admin y
        // "producto sin agregar" NO existen todavia (etapa 2, ver docs/DECISIONS.md "Borradores en SQL
        // Server"). Quien la llame debe haber chequeado antes PosBorradorSettings.Habilitado.
        public static Negocio.VentaBorrador CrearVentaBorrador(IEmpresaContext empresa)
        {
            Contratos.IVentaBorradorRepository repo = UsarPostgres
                ? (Contratos.IVentaBorradorRepository)new DatosPostgres.VentaBorradorPg(PgConnString, empresa.IdEmpresa)
                : new Datos.VentaBorrador(empresa);
            return new Negocio.VentaBorrador(repo);
        }

        // Taras de balanza del POS (ver docs/DECISIONS.md "Taras de balanza"). Solo Postgres: quien la llame debe haber
        // chequeado antes BalanzaTaraSettings.RegistroHabilitado (apagado con SqlServer).
        public static Negocio.TaraBalanza CrearTaraBalanza(IEmpresaContext empresa)
        {
            if (!UsarPostgres) throw new InvalidOperationException("Las taras de balanza solo se registran con Postgres.");
            return new Negocio.TaraBalanza(new DatosPostgres.TaraBalanzaPg(PgConnString, empresa.IdEmpresa));
        }

        // Certificado de la plataforma para el padron compartido (solo Postgres; ver PadronPlataformaService).
        public static DatosPostgres.PlataformaCertificadoArcaPg CrearPlataformaCertificadoArca()
        {
            return new DatosPostgres.PlataformaCertificadoArcaPg(PgConnString);
        }

        // Clave cifrada del pfx del certificado ARCA (solo Postgres; ver AfipConfigProvider).
        public static DatosPostgres.CertificadoArcaClavePg CrearCertificadoArcaClave(IEmpresaContext empresa)
        {
            return new DatosPostgres.CertificadoArcaClavePg(PgConnString, empresa.IdEmpresa);
        }

        // Borradores de Compras/Stock/Movimientos/Embutidos: Postgres (BorradorGenericoPg) o SQL Server
        // (Datos.BorradorGenerico), mismo criterio que CrearVentaBorrador. Quien la llame debe haber
        // chequeado antes BorradorGenericoSettings.Habilitado. Infraestructura separada de
        // CrearVentaBorrador: ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/Embutidos".
        public static Negocio.BorradorGenerico CrearBorradorGenerico(IEmpresaContext empresa)
        {
            Contratos.IBorradorGenericoRepository repo = UsarPostgres
                ? (Contratos.IBorradorGenericoRepository)new DatosPostgres.BorradorGenericoPg(PgConnString, empresa.IdEmpresa)
                : new Datos.BorradorGenerico(empresa);
            return new Negocio.BorradorGenerico(repo);
        }

        public static Negocio.Empresa CrearEmpresa(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return new Negocio.Empresa(empresa);

            var repo = new DatosPostgres.EmpresaPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Empresa(repo);
        }

        public static Negocio.OtrasClases CrearOtrasClases(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.OtrasClases(empresa, param);

            var repo = new DatosPostgres.OtrasClasesPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.OtrasClases(repo, empresa, param);
        }

        public static Negocio.Parametros CrearParametros(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return new Negocio.Parametros(empresa);

            var repo = new DatosPostgres.ParametrosPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Parametros(repo, empresa);
        }

        public static Negocio.Persona CrearPersona(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.Persona(empresa, param);

            var repo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Persona(repo, empresa, param);
        }

        public static Negocio.Sucursal CrearSucursal(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.Sucursal(empresa, param);

            var repo = new DatosPostgres.SucursalPg(PgConnString, empresa.IdEmpresa);
            return new Negocio.Sucursal(repo, empresa, param);
        }

        // "Eliminar usuario" (2026-12-30, ver docs/DECISIONS.md): solo Postgres. null con SQL Server: la opcion no se muestra.
        public static Negocio.EliminacionUsuario CrearEliminacionUsuario(IEmpresaContext empresa)
        {
            return UsarPostgres
                ? new Negocio.EliminacionUsuario(new DatosPostgres.EliminacionUsuarioPg(PgConnString, empresa.IdEmpresa))
                : null;
        }

        public static Negocio.Usuario CrearUsuario(IEmpresaContext empresa, IParametrosContext param = null)
        {
            if (!UsarPostgres) return new Negocio.Usuario(empresa, param);

            var sucursalRepo = new DatosPostgres.SucursalPg(PgConnString, empresa.IdEmpresa);
            var repo = new DatosPostgres.UsuarioPg(PgConnString, empresa.IdEmpresa, sucursalRepo);
            return new Negocio.Usuario(repo, empresa, param, sucursalRepo);
        }

        public static Negocio.Venta CrearVenta(IEmpresaContext empresa, IParametrosContext param = null)
        {
            // PosClaveUnicaRepo (POS sin conexion, 2026-11-26): solo lo usa agregarVentaConClave, que solo se llama con
            // PosOffline prendido. Construirlo no toca la base.
            if (!UsarPostgres)
                return new Negocio.Venta(empresa, param) { PosClaveUnicaRepo = CrearPosClaveUnicaRepository(empresa) };

            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var sucursalRepo = new DatosPostgres.SucursalPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            var repo = new DatosPostgres.VentaPg(PgConnString, empresa.IdEmpresa, personaRepo, sucursalRepo, corteRepo);
            return new Negocio.Venta(
                repo, empresa, param,
                ctaCteN: CrearCuentaCorriente(empresa, param),
                cierreCajaN: CrearCierreCaja(empresa, param),
                personaN: CrearPersona(empresa, param))
            {
                PosClaveUnicaRepo = CrearPosClaveUnicaRepository(empresa)
            };
        }

        // Clave unica de las operaciones del POS (posclaveunica / PosClaveUnica), segun DataEngine.
        public static Contratos.IPosClaveUnicaRepository CrearPosClaveUnicaRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return new Datos.PosClaveUnica(empresa);
            return new DatosPostgres.PosClaveUnicaPg(PgConnString, empresa.IdEmpresa);
        }

        // PC que perdio los datos del POS y cortes de conexion (posinstalacion + poscorte). Solo Postgres: quien la llame debe
        // haber chequeado antes PosOfflineDisponibilidad.InstalacionesDisponibles.
        public static Negocio.PosInstalacion CrearPosInstalacion(IEmpresaContext empresa)
        {
            return new Negocio.PosInstalacion(CrearPosInstalacionRepository(empresa));
        }

        public static Contratos.IPosInstalacionRepository CrearPosInstalacionRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) throw new InvalidOperationException("Las instalaciones del POS solo se registran con Postgres.");
            return new DatosPostgres.PosInstalacionPg(PgConnString, empresa.IdEmpresa);
        }

        // Historial de pesadas de la balanza (pesadabalanza + pesadaventa). Solo Postgres: quien la llame debe haber chequeado antes
        // PesadasSettings.Disponible.
        public static Negocio.PesadaBalanza CrearPesadaBalanza(IEmpresaContext empresa)
        {
            return new Negocio.PesadaBalanza(CrearPesadaBalanzaRepository(empresa));
        }

        public static Contratos.IPesadaBalanzaRepository CrearPesadaBalanzaRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) throw new InvalidOperationException("Las pesadas de la balanza solo se registran con Postgres.");
            return new DatosPostgres.PesadaBalanzaPg(PgConnString, empresa.IdEmpresa);
        }

        // Links de descarga de comprobantes enviados por WhatsApp (comprobantelink). Solo Postgres: quien la llame debe haber chequeado
        // antes ComprobanteLinkSettings.Disponible.
        public static Contratos.IComprobanteLinkRepository CrearComprobanteLinkRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) throw new InvalidOperationException("Los links de comprobantes solo se registran con Postgres.");
            return new DatosPostgres.ComprobanteLinkPg(PgConnString, empresa.IdEmpresa);
        }

        // Pagina publica del link: sin sesion ni empresa. null en SQL Server.
        public static Contratos.IComprobanteLinkPublicoRepository CrearComprobanteLinkPublicoRepository()
        {
            return UsarPostgres ? new DatosPostgres.ComprobanteLinkPublicoPg(PgConnString) : null;
        }

        // Visitas a la pagina de presentacion y su resumen para el superadministrador. Sin empresa. null en SQL Server.
        public static Contratos.IVisitaWebRepository CrearVisitaWebRepository()
        {
            return UsarPostgres ? new DatosPostgres.VisitaWebPg(PgConnString) : null;
        }

        // Presupuestos de un cliente para el historial de precios (2026-10-04, ver
        // docs/DECISIONS.md). Solo Postgres: en SQL Server devuelve null y quien lo usa lo trata
        // como "sin presupuestos" (el historial sigue mostrando solo Compras).
        public static Contratos.IPresupuestoClienteRepository CrearPresupuestoClienteRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.PresupuestoClientePg(PgConnString, empresa.IdEmpresa);
        }

        // Edicion de productos en planilla (2026-12-24 (h), ver docs/DECISIONS.md). Solo Postgres: en SQL Server devuelve null y
        // Productos no muestra la opcion.
        public static Contratos.IProductosPlanillaRepository CrearProductosPlanillaRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.ProductosPlanillaPg(PgConnString, empresa.IdEmpresa);
        }

        // Avisos de presupuestos vencidos y su extension (2026-12-23, ver docs/DECISIONS.md). Solo Postgres: en SQL Server
        // devuelve null (tampoco hay campana ni caducidad guardada).
        public static Contratos.IPresupuestoVencidoRepository CrearPresupuestoVencidoRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.PresupuestoVencidoPg(PgConnString, empresa.IdEmpresa);
        }

        // Busqueda de expendios por cliente real para el filtro "Persona" del modal de expendios de
        // Ventas/POS (2026-10-04, ver docs/DECISIONS.md). Solo Postgres: en SQL Server devuelve null
        // y el filtro responde con un mensaje claro en vez de ignorarse en silencio.
        public static Contratos.IExpendioClienteRepository CrearExpendioClienteRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.ExpendioClientePg(PgConnString, empresa.IdEmpresa);
        }

        // Sectores de punto de expendio elegidos por usuario (2026-12-22, ver docs/DECISIONS.md). Solo Postgres: null en SQL Server.
        public static Contratos.IPermisoSectoresExpendioRepository CrearPermisoSectoresExpendioRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.PermisoSectoresExpendioPg(PgConnString, empresa.IdEmpresa);
        }

        // "Últimos cargados" de Stock, Movimientos, Elaborados, Pagos, Egresos y Ventas (2026-12-22, ver docs/DECISIONS.md).
        // Solo Postgres: en SQL Server devuelve null y la pantalla no ofrece el botón.
        public static Contratos.IRegistrosRecientesRepository? CrearRegistrosRecientes(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            var sucursalRepo = new DatosPostgres.SucursalPg(PgConnString, empresa.IdEmpresa);
            var personaRepo = new DatosPostgres.PersonaPg(PgConnString, empresa.IdEmpresa);
            var corteRepo = new DatosPostgres.CortePg(PgConnString, empresa.IdEmpresa, personaRepo);
            return new DatosPostgres.RegistrosRecientesPg(PgConnString, empresa.IdEmpresa,
                new DatosPostgres.VentaPg(PgConnString, empresa.IdEmpresa, personaRepo, sucursalRepo, corteRepo));
        }

        // Conteo previo de un listado de ventas, para avisar antes de una busqueda pesada (2026-11-26, ver
        // docs/DECISIONS.md). Solo Postgres: en SQL Server devuelve null y simplemente no se avisa.
        public static Contratos.IConteoVentasRepository CrearConteoVentasRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.ConteoVentasPg(PgConnString, empresa.IdEmpresa);
        }

        // Auditoria de las autorizaciones provisorias del POS (2026-11-03, ver docs/DECISIONS.md). Solo Postgres: en SQL
        // Server devuelve null y quien lo usa lo trata como "no se puede autorizar" (falla cerrada).
        public static Contratos.IAutorizacionPosRepository CrearAutorizacionPosRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.AutorizacionPosPg(PgConnString, empresa.IdEmpresa);
        }

        // Auditoria de las autorizaciones de otro usuario al guardar (Elaborados, Stock, Movimientos, Compras): Postgres o
        // SQL Server segun DataEngine.
        public static Contratos.IAutorizacionRegistroRepository CrearAutorizacionRegistroRepository(IEmpresaContext empresa)
        {
            return UsarPostgres
                ? (Contratos.IAutorizacionRegistroRepository)new DatosPostgres.AutorizacionRegistroPg(PgConnString, empresa.IdEmpresa)
                : new Datos.AutorizacionRegistroSql(empresa);
        }

        // Lista de lo que un operador cargo desde cierta fecha en Stock/Movimientos/Elaborados (menu "Cargas" del POS, 2026-11-18, ver
        // docs/DECISIONS.md "Cargas desde el POS"). Solo Postgres: en SQL Server devuelve null y el POS muestra el menu sin la lista.
        public static Contratos.ICargasPosRepository CrearCargasPosRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return null;

            return new DatosPostgres.CargasPosPg(PgConnString, empresa.IdEmpresa);
        }

        // Modulo "Actividades" (solo admin, 2026-09-07, pedido explicito del usuario -- ver
        // docs/DECISIONS.md). Portado a SQL Server el 2026-09-16 (ver docs/DECISIONS.md) -- de las
        // 6 fuentes, "Cambios de precio" queda excluida en SQL Server por falta de historial real
        // (ver docs/GAPS.md); Datos.Actividad devuelve un DataTable vacio para ese metodo puntual.
        public static Contratos.IActividadRepository CrearActividadRepository(IEmpresaContext empresa)
        {
            if (!UsarPostgres) return new Datos.Actividad(empresa);

            return new DatosPostgres.ActividadPg(PgConnString, empresa.IdEmpresa);
        }
    }
}
