using System;
using System.Collections.Generic;
using System.Linq;
using Npgsql;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Implementacion Postgres de Contratos.ITaraBalanzaRepository: ventataraepisodio y ventataralinea (taras de balanza del
    // POS, ver migraciones 20261207-Create_ventatara.sql y 20261209-Alter_ventatara_reglas_y_tarakg.sql y docs/DECISIONS.md "Taras de balanza"). RLS por empresa: DbPg setea
    // el tenant en cada operacion. Las horas se calculan con now() de la BASE menos las duraciones del navegador.
    public class TaraBalanzaPg : Contratos.ITaraBalanzaRepository
    {
        private const string ColumnasEpisodio =
            "e.id, e.idempresa, e.idsucursal, s.sucursal AS nombresucursal, e.idoperador, u.nombre AS nombreoperador, e.idusuariosesion, " +
            "e.pantalla, e.posinstanceid, e.idepisodio, e.tipo, e.motivocierre, e.confirmacion, e.tarakg, e.taraobservada, e.negativomaxkg, e.cortadaantes, " +
            "e.taraborrada, e.cruces, e.horatara, e.horanegativo, e.horaprimercruce, e.horafin, e.cantlineas, e.importe, e.diferencia, " +
            "e.creado, e.revision, e.revisadapor, r.nombre AS nombrerevisor, e.revisadaen, e.comentariorevision";

        private const string JoinsEpisodio =
            "LEFT JOIN usuarios u ON u.id = e.idoperador LEFT JOIN usuarios r ON r.id = e.revisadapor " +
            "LEFT JOIN sucursal s ON s.idsucursal = e.idsucursal ";

        // La venta se resuelve por el carrito: clientid de la linea -> ventaborrador.idventa (NULL si no se cerro).
        private const string ColumnasLinea =
            "l.id, l.idepisodio, l.estado, l.idcorte, l.codigo, l.producto, l.preciokg, l.cantkg, l.kgrealposible, l.importe, " +
            "l.diferencia, l.clientid, l.hora, b.idventa";

        private const string JoinVentaLinea =
            "LEFT JOIN ventaborrador b ON b.idempresa = l.idempresa AND b.clientid = l.clientid ";

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public TaraBalanzaPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        private static DateTime? FechaNula(System.Data.IDataRecord dr, string columna)
        {
            object valor = dr[columna];
            return valor == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(valor);
        }

        private static string Texto(System.Data.IDataRecord dr, string columna)
        {
            object valor = dr[columna];
            return valor == DBNull.Value ? null : Convert.ToString(valor);
        }

        private static Entidades.TaraBalanzaEpisodio MapearEpisodio(System.Data.IDataRecord dr)
        {
            object revisadaPor = dr["revisadapor"];
            return new Entidades.TaraBalanzaEpisodio
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                IdSucursal = Convert.ToInt32(dr["idsucursal"]),
                NombreSucursal = Texto(dr, "nombresucursal"),
                IdOperador = Convert.ToInt32(dr["idoperador"]),
                NombreOperador = Texto(dr, "nombreoperador"),
                IdUsuarioSesion = Convert.ToInt32(dr["idusuariosesion"]),
                Pantalla = Convert.ToString(dr["pantalla"]),
                PosInstanceId = Texto(dr, "posinstanceid"),
                IdEpisodio = (Guid)dr["idepisodio"],
                Tipo = Convert.ToString(dr["tipo"]),
                MotivoCierre = Convert.ToString(dr["motivocierre"]),
                Confirmacion = Texto(dr, "confirmacion"),
                TaraKg = Convert.ToDecimal(dr["tarakg"]),
                TaraObservada = Convert.ToBoolean(dr["taraobservada"]),
                NegativoMaxKg = Convert.ToDecimal(dr["negativomaxkg"]),
                CortadaAntes = Convert.ToBoolean(dr["cortadaantes"]),
                TaraBorrada = Convert.ToBoolean(dr["taraborrada"]),
                Cruces = Convert.ToInt32(dr["cruces"]),
                HoraTara = FechaNula(dr, "horatara"),
                HoraNegativo = Convert.ToDateTime(dr["horanegativo"]),
                HoraPrimerCruce = FechaNula(dr, "horaprimercruce"),
                HoraFin = Convert.ToDateTime(dr["horafin"]),
                CantLineas = Convert.ToInt32(dr["cantlineas"]),
                Importe = Convert.ToDecimal(dr["importe"]),
                Diferencia = Convert.ToDecimal(dr["diferencia"]),
                Creado = Convert.ToDateTime(dr["creado"]),
                Revision = Texto(dr, "revision"),
                RevisadaPor = revisadaPor == DBNull.Value ? (int?)null : Convert.ToInt32(revisadaPor),
                NombreRevisor = Texto(dr, "nombrerevisor"),
                RevisadaEn = FechaNula(dr, "revisadaen"),
                ComentarioRevision = Texto(dr, "comentariorevision")
            };
        }

        private static Entidades.TaraBalanzaLinea MapearLinea(System.Data.IDataRecord dr)
        {
            object clientId = dr["clientid"];
            object idVenta = dr["idventa"];
            return new Entidades.TaraBalanzaLinea
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEpisodio = Convert.ToInt32(dr["idepisodio"]),
                Estado = Convert.ToString(dr["estado"]),
                IdCorte = Convert.ToInt32(dr["idcorte"]),
                Codigo = Convert.ToString(dr["codigo"]),
                Producto = Convert.ToString(dr["producto"]),
                PrecioKg = Convert.ToDecimal(dr["preciokg"]),
                CantKg = Convert.ToDecimal(dr["cantkg"]),
                KgRealPosible = Convert.ToDecimal(dr["kgrealposible"]),
                Importe = Convert.ToDecimal(dr["importe"]),
                Diferencia = Convert.ToDecimal(dr["diferencia"]),
                ClientId = clientId == DBNull.Value ? (Guid?)null : (Guid)clientId,
                Hora = Convert.ToDateTime(dr["hora"]),
                IdVenta = idVenta == DBNull.Value ? (int?)null : Convert.ToInt32(idVenta)
            };
        }

        private static DateTime SinKind(DateTime valor)
        {
            return DateTime.SpecifyKind(valor, DateTimeKind.Unspecified);
        }

        private static NpgsqlParameter Arreglo(string nombre, NpgsqlDbType tipo, Array valores)
        {
            return new NpgsqlParameter(nombre, NpgsqlDbType.Array | tipo) { Value = valores };
        }

        public int Registrar(Entidades.TaraBalanzaEpisodio episodio)
        {
            if (episodio == null) throw new ArgumentNullException(nameof(episodio));
            var lineas = episodio.Lineas ?? new List<Entidades.TaraBalanzaLinea>();

            // Una sola sentencia (CTE): el episodio y sus lineas se guardan juntos o no se guarda nada. ON CONFLICT evita
            // duplicar un reenvio del mismo idepisodio; en ese caso el CTE no devuelve filas y tampoco inserta lineas.
            // Las lineas llegan como arreglos paralelos (unnest) para no armar JSON en netstandard2.0.
            object id = DbPg.Scalar(_connectionString, _idEmpresa, @"
                WITH ep AS (
                    INSERT INTO ventataraepisodio
                        (idempresa, idsucursal, idoperador, idusuariosesion, pantalla, posinstanceid, idepisodio, tipo, motivocierre,
                         confirmacion, tarakg, taraobservada, negativomaxkg, cortadaantes, taraborrada, cruces,
                         horatara, horanegativo, horaprimercruce, horafin, cantlineas, importe, diferencia, creado)
                    VALUES
                        (@idEmpresa, @idSucursal, @idOperador, @idUsuarioSesion, @pantalla, @posInstanceId, @idEpisodio, @tipo, @motivo,
                         @confirmacion, @taraKg, @taraObservada, @negativoMaxKg, @cortadaAntes, @taraBorrada, @cruces,
                         now() - (@segTara * interval '1 second'),
                         now() - (@segNegativo * interval '1 second'),
                         now() - (@segCruce * interval '1 second'),
                         now() - (@segFin * interval '1 second'),
                         @cantLineas, @importe, @diferencia, now())
                    ON CONFLICT (idempresa, idepisodio) DO NOTHING
                    RETURNING id
                ), lin AS (
                    INSERT INTO ventataralinea
                        (idempresa, idepisodio, estado, idcorte, codigo, producto, preciokg, cantkg, kgrealposible, importe, diferencia,
                         clientid, hora)
                    SELECT @idEmpresa, ep.id, x.estado, x.idcorte, x.codigo, x.producto, x.preciokg, x.cantkg, x.kgrealposible,
                           x.importe, x.diferencia, x.clientid, now() - (x.segatras * interval '1 second')
                    FROM ep
                    CROSS JOIN unnest(@estados, @idCortes, @codigos, @productos, @precios, @cants, @reales, @importes, @diferencias,
                                      @clientIds, @segAtras)
                        AS x(estado, idcorte, codigo, producto, preciokg, cantkg, kgrealposible, importe, diferencia, clientid, segatras)
                    RETURNING 1
                )
                SELECT id FROM ep;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idSucursal", episodio.IdSucursal);
                    p.AddWithValue("idOperador", episodio.IdOperador);
                    p.AddWithValue("idUsuarioSesion", episodio.IdUsuarioSesion);
                    p.AddWithValue("pantalla", episodio.Pantalla);
                    p.Add(new NpgsqlParameter("posInstanceId", NpgsqlDbType.Text) { Value = (object)episodio.PosInstanceId ?? DBNull.Value });
                    p.Add(new NpgsqlParameter("idEpisodio", NpgsqlDbType.Uuid) { Value = episodio.IdEpisodio });
                    p.AddWithValue("tipo", episodio.Tipo);
                    p.AddWithValue("motivo", episodio.MotivoCierre);
                    p.Add(new NpgsqlParameter("confirmacion", NpgsqlDbType.Varchar) { Value = (object)episodio.Confirmacion ?? DBNull.Value });
                    p.AddWithValue("taraKg", episodio.TaraKg);
                    p.AddWithValue("taraObservada", episodio.TaraObservada);
                    p.AddWithValue("negativoMaxKg", episodio.NegativoMaxKg);
                    p.AddWithValue("cortadaAntes", episodio.CortadaAntes);
                    p.AddWithValue("taraBorrada", episodio.TaraBorrada);
                    p.AddWithValue("cruces", episodio.Cruces);
                    p.Add(new NpgsqlParameter("segTara", NpgsqlDbType.Double) { Value = episodio.SegundosDesdeTara.HasValue ? (object)episodio.SegundosDesdeTara.Value : DBNull.Value });
                    p.Add(new NpgsqlParameter("segNegativo", NpgsqlDbType.Double) { Value = episodio.SegundosDesdeNegativo });
                    p.Add(new NpgsqlParameter("segCruce", NpgsqlDbType.Double) { Value = episodio.SegundosDesdePrimerCruce.HasValue ? (object)episodio.SegundosDesdePrimerCruce.Value : DBNull.Value });
                    p.Add(new NpgsqlParameter("segFin", NpgsqlDbType.Double) { Value = episodio.SegundosDesdeFin });
                    p.AddWithValue("cantLineas", lineas.Count);
                    p.AddWithValue("importe", episodio.Importe);
                    p.AddWithValue("diferencia", episodio.Diferencia);

                    p.Add(Arreglo("estados", NpgsqlDbType.Text, lineas.Select(l => l.Estado).ToArray()));
                    p.Add(Arreglo("idCortes", NpgsqlDbType.Integer, lineas.Select(l => l.IdCorte).ToArray()));
                    p.Add(Arreglo("codigos", NpgsqlDbType.Text, lineas.Select(l => l.Codigo ?? "").ToArray()));
                    p.Add(Arreglo("productos", NpgsqlDbType.Text, lineas.Select(l => l.Producto ?? "").ToArray()));
                    p.Add(Arreglo("precios", NpgsqlDbType.Numeric, lineas.Select(l => l.PrecioKg).ToArray()));
                    p.Add(Arreglo("cants", NpgsqlDbType.Numeric, lineas.Select(l => l.CantKg).ToArray()));
                    p.Add(Arreglo("reales", NpgsqlDbType.Numeric, lineas.Select(l => l.KgRealPosible).ToArray()));
                    p.Add(Arreglo("importes", NpgsqlDbType.Numeric, lineas.Select(l => l.Importe).ToArray()));
                    p.Add(Arreglo("diferencias", NpgsqlDbType.Numeric, lineas.Select(l => l.Diferencia).ToArray()));
                    p.Add(Arreglo("clientIds", NpgsqlDbType.Uuid, lineas.Select(l => l.ClientId).ToArray()));
                    p.Add(Arreglo("segAtras", NpgsqlDbType.Double, lineas.Select(l => l.SegundosAtras).ToArray()));
                });

            return id == null || id == DBNull.Value ? 0 : Convert.ToInt32(id);
        }

        public List<Entidades.TaraBalanzaEpisodio> ListarPorRango(DateTime desde, DateTime hasta)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasEpisodio + " FROM ventataraepisodio e " + JoinsEpisodio +
                "WHERE e.idempresa = @idEmpresa AND e.horafin BETWEEN @desde AND @hasta ORDER BY e.horafin DESC, e.id DESC;",
                MapearEpisodio,
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("desde", SinKind(desde));
                    p.AddWithValue("hasta", SinKind(hasta));
                });
        }

        public Entidades.TaraBalanzaEpisodio Obtener(int id)
        {
            var lista = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasEpisodio + " FROM ventataraepisodio e " + JoinsEpisodio +
                "WHERE e.idempresa = @idEmpresa AND e.id = @id;",
                MapearEpisodio,
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", id);
                });
            if (lista.Count == 0) return null;

            var episodio = lista[0];
            episodio.Lineas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasLinea + " FROM ventataralinea l " + JoinVentaLinea +
                "WHERE l.idempresa = @idEmpresa AND l.idepisodio = @id ORDER BY l.hora, l.id;",
                MapearLinea,
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", id);
                });
            return episodio;
        }

        public List<Entidades.TaraBalanzaLinea> ListarLineasConVenta(IReadOnlyCollection<int> idsVenta)
        {
            if (idsVenta == null || idsVenta.Count == 0) return new List<Entidades.TaraBalanzaLinea>();

            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasLinea + " FROM ventataralinea l " +
                "JOIN ventaborrador b ON b.idempresa = l.idempresa AND b.clientid = l.clientid " +
                "WHERE l.idempresa = @idEmpresa AND b.idventa = ANY(@idsVenta) ORDER BY b.idventa, l.hora, l.id;",
                MapearLinea,
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.Add(Arreglo("idsVenta", NpgsqlDbType.Integer, idsVenta.ToArray()));
                });
        }

        public bool Revisar(int id, string revision, string comentario, int idUsuario)
        {
            int filas = DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE ventataraepisodio
                SET revision = @revision, revisadapor = @idUsuario, revisadaen = now(), comentariorevision = @comentario
                WHERE idempresa = @idEmpresa AND id = @id;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", id);
                    p.AddWithValue("revision", (object)revision ?? DBNull.Value);
                    p.AddWithValue("idUsuario", idUsuario);
                    p.AddWithValue("comentario", (object)comentario ?? DBNull.Value);
                });
            return filas > 0;
        }
    }
}
