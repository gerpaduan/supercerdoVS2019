// Tests de las reglas del listado de Egresos de Caja (WebCore.Helpers.EgresosCajaListado): "Hasta" incluye su minuto, la
// primera fecha que ve cada persona y el filtro "Atencion".
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class EgresosCajaListadoTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 8);

        [Fact]
        public void Hasta_SinSegundos_IncluyeTodoElMinuto()
        {
            Assert.Equal(new DateTime(2026, 12, 8, 13, 0, 59, 997), EgresosCajaListado.CompletarHasta(new DateTime(2026, 12, 8, 13, 0, 0)));
            Assert.Equal(new DateTime(2026, 12, 8, 23, 59, 59, 997), EgresosCajaListado.CompletarHasta(new DateTime(2026, 12, 8, 23, 59, 0)));
        }

        [Fact]
        public void Hasta_EnCero_EsElDiaEntero_YConSegundosNoSeToca()
        {
            Assert.Equal(new DateTime(2026, 12, 8, 23, 59, 59), EgresosCajaListado.CompletarHasta(Hoy));
            Assert.Equal(new DateTime(2026, 12, 8, 23, 59, 59), EgresosCajaListado.CompletarHasta(new DateTime(2026, 12, 8, 23, 59, 59)));
        }

        private static Entidades.Usuario ConDiasDeVista(int dias) => new Entidades.Usuario
        {
            Id = 7,
            Permisos = new List<Entidades.PermisosUsuarios>
            {
                new Entidades.PermisosUsuarios
                {
                    DiasPermitidosVer = dias,
                    Formulario = new Entidades.Formulario { FormConsulta = Entidades.Permisos.EgresoCaja.VerEgresosCaja }
                }
            }
        };

        [Fact]
        public void PrimeraFechaVisible_SigueLosDiasDelPermiso()
        {
            Assert.Equal(new DateTime(2026, 12, 5), EgresosCajaListado.PrimeraFechaVisible(ConDiasDeVista(3), Hoy));
            Assert.Equal(Hoy, EgresosCajaListado.PrimeraFechaVisible(new Entidades.Usuario { Id = 7 }, Hoy));
        }

        [Fact]
        public void PrimeraFechaVisible_AdminOPermisoEnorme_SinLimite()
        {
            Assert.Null(EgresosCajaListado.PrimeraFechaVisible(new Entidades.Usuario { Admin = true }, Hoy));
            Assert.Null(EgresosCajaListado.PrimeraFechaVisible(ConDiasDeVista(1000000), Hoy));
        }

        // La columna de descripcion lleva acento en SQL Server y no en Postgres.
        [Theory]
        [InlineData("Descripcion")]
        [InlineData("Descripción")]
        public void Texto_BuscaEnDescripcionYDetalle(string columnaDescripcion)
        {
            var dt = new DataTable();
            dt.Columns.Add("id", typeof(int));
            foreach (var c in new[] { columnaDescripcion, "Detalle", "Actualizado Por" }) dt.Columns.Add(c, typeof(string));
            dt.Rows.Add(1, "Bolsas grandes", DBNull.Value, DBNull.Value);
            dt.Rows.Add(2, "Entrega", "sobre azul\nlo retiró Juan, con BOLSAS", DBNull.Value);
            dt.Rows.Add(3, "Entrega", "", "Bolsaro");

            int[] Buscar(string? texto, bool quien = false) =>
                EgresosCajaListado.FiltrarPorTexto(dt, texto, quien).Rows.Cast<DataRow>().Select(r => (int)r["id"]).ToArray();

            Assert.Equal(new[] { 1, 2 }, Buscar("bolsas"));
            Assert.Equal(new[] { 2 }, Buscar("retiró juan"));
            Assert.Equal(new[] { 1, 2, 3 }, Buscar("bolsa", quien: true));
            Assert.Empty(Buscar("100%"));
            Assert.Equal(3, Buscar("").Length);
            Assert.Equal(3, Buscar(null).Length);
        }

        [Theory]
        [InlineData("", "/Cajas/EgresosCaja")]
        [InlineData(null, "/Cajas/EgresosCaja")]
        [InlineData("?ajax=true&_=1767200000", "/Cajas/EgresosCaja")]
        [InlineData("?idTipoEgresoCaja=200&descripcion=a%26b&fechaDesde=2026-12-30T00%3A00&ajax=true&_=17", "/Cajas/EgresosCaja?idTipoEgresoCaja=200&descripcion=a%26b&fechaDesde=2026-12-30T00%3A00")]
        [InlineData("?recientes=true", "/Cajas/EgresosCaja?recientes=true")]
        public void RutaParaVolver_ConservaLosFiltrosYSacaLosDeAjax(string? consulta, string esperada)
        {
            Assert.Equal(esperada, EgresosCajaListado.RutaParaVolver("/Cajas/EgresosCaja", consulta));
        }

        // 1 = pendiente, 2 = atendido, 3 = no requiere atencion (no viene en el diccionario).
        private static int[] Filtrar(string filtro)
        {
            var dt = new DataTable();
            dt.Columns.Add("id", typeof(int));
            foreach (int id in new[] { 1, 2, 3 }) dt.Rows.Add(id);

            var atenciones = new Dictionary<int, Entidades.AtencionEgresoCaja>
            {
                { 1, new Entidades.AtencionEgresoCaja { IdEgresoCaja = 1, Requiere = true } },
                { 2, new Entidades.AtencionEgresoCaja { IdEgresoCaja = 2, Requiere = true, FechaAtencion = Hoy } }
            };

            return EgresosCajaListado.FiltrarPorAtencion(dt, atenciones, EgresosCajaListado.NormalizarFiltroAtencion(filtro))
                .Rows.Cast<DataRow>().Select(r => (int)r["id"]).ToArray();
        }

        [Fact]
        public void FiltroAtencion_SeparaPendientesYAtendidos()
        {
            Assert.Equal(new[] { 1, 2, 3 }, Filtrar("todos"));
            Assert.Equal(new[] { 1, 2 }, Filtrar("requieren"));
            Assert.Equal(new[] { 1 }, Filtrar("sinatender"));
            Assert.Equal(new[] { 2 }, Filtrar("atendidos"));
            Assert.Equal(new[] { 1, 2, 3 }, Filtrar("cualquier cosa"));
        }
    }
}
