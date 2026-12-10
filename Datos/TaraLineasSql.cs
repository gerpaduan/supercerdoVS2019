using System;
using System.Collections.Generic;
using System.Data;
using Utilidades;

namespace Datos
{
    // Tara de balanza por linea en SQL Server para Movimientos, Stock y Elaborados (2026-12-10, docs/DECISIONS.md "Taras de
    // balanza"). Los SP de insercion y de lectura no se tocan (los usa el escritorio): la tara se completa despues del insert y
    // se lee aparte. Todo va detras de COL_LENGTH: si todavia no se corrio
    // Datos/DB-Procedures/20261210-Alter_CortePor_add_TaraKg.sql la carga sigue andando igual, solo que sin tara.
    // Los nombres de tabla y columna son constantes del codigo, nunca datos del usuario.
    internal sealed class TaraLineasSql
    {
        internal static readonly TaraLineasSql Movimiento = new TaraLineasSql("CortePorMovimiento", "idCorteMovimiento", "idMovimientos");
        internal static readonly TaraLineasSql Compra = new TaraLineasSql("CortePorCompra", "idCortePorCompra", "idCompra");
        internal static readonly TaraLineasSql Embutido = new TaraLineasSql("CortePorEmbutido", "idCorteEmbutido", "idEmbutido");

        private readonly string _sqlGuardar;
        private readonly string _sqlLeer;

        private TaraLineasSql(string tabla, string columnaId, string columnaCabecera)
        {
            // La linea recien insertada es la de mayor id de esa cabecera y ese corte (los SP no devuelven el id y las lineas
            // de un registro se insertan de a una, en orden).
            _sqlGuardar = "IF COL_LENGTH('dbo." + tabla + "', 'taraKg') IS NOT NULL EXEC sp_executesql N'"
                + "UPDATE dbo." + tabla + " SET taraKg = @taraKg WHERE " + columnaId + " = (SELECT MAX(" + columnaId + ") FROM dbo." + tabla
                + " WHERE " + columnaCabecera + " = @idCabecera AND idCorte = @idCorte);', "
                + "N'@taraKg decimal(10,3), @idCabecera int, @idCorte int', @taraKg = @taraKg, @idCabecera = @idCabecera, @idCorte = @idCorte;";
            _sqlLeer = "IF COL_LENGTH('dbo." + tabla + "', 'taraKg') IS NOT NULL EXEC sp_executesql N'"
                + "SELECT " + columnaId + " AS idLinea, taraKg FROM dbo." + tabla + " WHERE " + columnaCabecera + " = @idCabecera;', "
                + "N'@idCabecera int', @idCabecera = @idCabecera;";
        }

        // Llamar justo despues de insertar la linea. Sin tara no hace nada.
        internal void Guardar(IEmpresaContext empresa, int idCabecera, int idCorte, decimal? taraKg)
        {
            if (!taraKg.HasValue || taraKg.Value <= 0m) return;
            Db.NonQuery(empresa, _sqlGuardar, CommandType.Text, p =>
            {
                p.AddWithValue("@taraKg", Math.Round(taraKg.Value, 3));
                p.Add("@idCabecera", SqlDbType.Int).Value = idCabecera;
                p.Add("@idCorte", SqlDbType.Int).Value = idCorte;
            });
        }

        // idLinea -> tara, solo las lineas que la tienen.
        internal Dictionary<int, decimal> Leer(IEmpresaContext empresa, int idCabecera)
        {
            // Sin filtrar por taraKg en la consulta (los NULL se descartan aca): un filtro sobre la columna nueva hace que SQL Server
            // le calcule estadisticas la primera vez, y en el Express local eso colgo la lectura por memoria (2026-12-10).
            var taras = new Dictionary<int, decimal>();
            Db.Reader(empresa, _sqlLeer, CommandType.Text,
                dr =>
                {
                    if (dr["taraKg"] != DBNull.Value) taras[Convert.ToInt32(dr["idLinea"])] = Convert.ToDecimal(dr["taraKg"]);
                    return true;
                },
                p => p.Add("@idCabecera", SqlDbType.Int).Value = idCabecera);
            return taras;
        }
    }
}
