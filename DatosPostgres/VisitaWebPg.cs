using System;
using System.Collections.Generic;
using Npgsql;

namespace DatosPostgres
{
    // Visitas a la pagina de presentacion (migracion 20261230). Lo publico escribe por funciones de la base; el resumen lee con el rol
    // carnisys_sysadmin_bypass, como SystemAdministrationPg. Ver docs/DECISIONS.md "Visitas y publicidad".
    public class VisitaWebPg : Contratos.IVisitaWebRepository
    {
        private const int SinEmpresa = 0;
        private readonly string _connectionString;

        public VisitaWebPg(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
        }

        public bool TablaDisponible() =>
            Convert.ToBoolean(DbPg.Scalar(_connectionString, SinEmpresa, "SELECT to_regclass('public.visitaweb') IS NOT NULL"));

        public bool Registrar(string origen, string codigoHash, string ip, string dispositivo, bool usaElSistema)
        {
            return Convert.ToBoolean(DbPg.Scalar(_connectionString, SinEmpresa,
                "SELECT visitaweb_registrar(@origen, @codigo, @ip, @dispositivo, @usa)",
                p =>
                {
                    p.AddWithValue("origen", origen);
                    p.AddWithValue("codigo", NpgsqlTypes.NpgsqlDbType.Text, (object)codigoHash ?? DBNull.Value);
                    p.AddWithValue("ip", ip);
                    p.AddWithValue("dispositivo", dispositivo);
                    p.AddWithValue("usa", usaElSistema);
                }));
        }

        public void Escribio(string dispositivo) =>
            DbPg.NonQuery(_connectionString, SinEmpresa, "SELECT visitaweb_escribio(@dispositivo)", p => p.AddWithValue("dispositivo", dispositivo));

        public void ComprobanteVisto(string codigoHash) =>
            DbPg.NonQuery(_connectionString, SinEmpresa, "SELECT comprobantelink_visto(@codigo)", p => p.AddWithValue("codigo", codigoHash));

        public Entidades.VisitasResumen Resumen(DateTime mes)
        {
            var desde = new DateTime(mes.Year, mes.Month, 1);
            using (var cn = new NpgsqlConnection(_connectionString))
            {
                cn.Open();
                using (var tx = cn.BeginTransaction())
                {
                    using (var rol = new NpgsqlCommand("SET LOCAL ROLE carnisys_sysadmin_bypass;", cn, tx))
                        rol.ExecuteNonQuery();

                    // Solo lectura: al salir sin commit la transaccion se descarta y el rol con ella.
                    var resumen = new Entidades.VisitasResumen();
                    Leer(cn, tx, desde, @"
                        SELECT count(*) FILTER (WHERE NOT usaelsistema) AS visitas,
                               count(DISTINCT iphash) FILTER (WHERE NOT usaelsistema) AS ips,
                               count(DISTINCT dispositivohash) FILTER (WHERE NOT usaelsistema) AS dispositivos,
                               count(escribio) FILTER (WHERE NOT usaelsistema) AS escribieron,
                               count(*) FILTER (WHERE usaelsistema) AS delsistema,
                               (SELECT min(fecha) FROM visitaweb) AS primera,
                               EXISTS (SELECT 1 FROM ipprovincia) AS hayprovincias
                          FROM visitaweb WHERE fecha >= @desde AND fecha < @hasta;",
                        dr =>
                        {
                            resumen.Visitas = Convert.ToInt32(dr["visitas"]);
                            resumen.IpDistintas = Convert.ToInt32(dr["ips"]);
                            resumen.Dispositivos = Convert.ToInt32(dr["dispositivos"]);
                            resumen.Escribieron = Convert.ToInt32(dr["escribieron"]);
                            resumen.DelSistema = Convert.ToInt32(dr["delsistema"]);
                            resumen.PrimeraVisita = dr["primera"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["primera"]);
                            resumen.HayProvincias = Convert.ToBoolean(dr["hayprovincias"]);
                        });
                    resumen.Origenes = Renglones(cn, tx, desde, "origen");
                    resumen.Lugares = Renglones(cn, tx, desde, "COALESCE(lugar, '')");

                    // Los links son los enviados en el mes; las visitas, las del mes (pueden venir de un link enviado antes).
                    Leer(cn, tx, desde, @"
                        WITH enviados AS (
                            SELECT idempresa, count(*) AS links, count(*) FILTER (WHERE visto IS NOT NULL OR descargas > 0) AS abiertos,
                                   count(*) FILTER (WHERE descargas > 0) AS descargados
                              FROM comprobantelink WHERE creado >= @desde AND creado < @hasta GROUP BY idempresa),
                        llegadas AS (
                            SELECT idempresa, count(*) AS visitas, count(escribio) AS escribieron
                              FROM visitaweb
                             WHERE fecha >= @desde AND fecha < @hasta AND origen = 'factura' AND NOT usaelsistema AND idempresa IS NOT NULL
                             GROUP BY idempresa)
                        SELECT idempresa, COALESCE(NULLIF(trim(e.nombrefantasia), ''), e.razonsocialafip, '') AS comercio,
                               COALESCE(s.links, 0) AS links, COALESCE(s.abiertos, 0) AS abiertos, COALESCE(s.descargados, 0) AS descargados,
                               COALESCE(l.visitas, 0) AS visitas, COALESCE(l.escribieron, 0) AS escribieron
                          FROM enviados s FULL JOIN llegadas l USING (idempresa) LEFT JOIN empresas e USING (idempresa)
                         ORDER BY visitas DESC, links DESC, comercio;",
                        dr => resumen.Comercios.Add(new Entidades.VisitasComercio
                        {
                            IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                            Comercio = Convert.ToString(dr["comercio"]),
                            Links = Convert.ToInt32(dr["links"]),
                            Abiertos = Convert.ToInt32(dr["abiertos"]),
                            Descargados = Convert.ToInt32(dr["descargados"]),
                            Visitas = Convert.ToInt32(dr["visitas"]),
                            Escribieron = Convert.ToInt32(dr["escribieron"])
                        }));
                    return resumen;
                }
            }
        }

        // columna: siempre una expresion fija de esta clase, nunca un dato de afuera.
        private static List<Entidades.VisitasRenglon> Renglones(NpgsqlConnection cn, NpgsqlTransaction tx, DateTime desde, string columna)
        {
            var renglones = new List<Entidades.VisitasRenglon>();
            Leer(cn, tx, desde, "SELECT " + columna + @" AS nombre, count(*) AS visitas, count(escribio) AS escribieron
                  FROM visitaweb WHERE fecha >= @desde AND fecha < @hasta AND NOT usaelsistema GROUP BY 1 ORDER BY 2 DESC, 1;",
                dr => renglones.Add(new Entidades.VisitasRenglon
                {
                    Nombre = Convert.ToString(dr["nombre"]),
                    Visitas = Convert.ToInt32(dr["visitas"]),
                    Escribieron = Convert.ToInt32(dr["escribieron"])
                }));
            return renglones;
        }

        private static void Leer(NpgsqlConnection cn, NpgsqlTransaction tx, DateTime desde, string sql, Action<NpgsqlDataReader> porFila)
        {
            using (var cmd = new NpgsqlCommand(sql, cn, tx))
            {
                cmd.Parameters.AddWithValue("desde", desde);
                cmd.Parameters.AddWithValue("hasta", desde.AddMonths(1));
                using (var dr = cmd.ExecuteReader())
                    while (dr.Read())
                        porFila(dr);
            }
        }
    }
}
