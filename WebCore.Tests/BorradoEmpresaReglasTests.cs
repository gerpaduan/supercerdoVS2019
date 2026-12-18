// Tests de las reglas de la pantalla "Eliminar empresa" (WebCore.Helpers.BorradoEmpresaReglas). Ver
// docs/03-modulos/administracion-sistema.md "Borrado de empresas" (2026-12-18). Las mismas reglas duras las
// vuelve a verificar la funcion empresa_borrar de la base (probada contra la base local, ver DECISIONS).
using WebCore.Helpers;

namespace WebCore.Tests
{
    public sealed class BorradoEmpresaReglasTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 18, 20, 0, 0, DateTimeKind.Utc);
        private const int Horas = 24;
        private const int EmpresaSesion = 1;

        private static BorradoEmpresaReglas.EstadoEmpresa Demo() =>
            new BorradoEmpresaReglas.EstadoEmpresa { IdEmpresa = 13, EsDemo = true, Activa = true };

        private static BorradoEmpresaReglas.EstadoEmpresa Real(bool activa, DateTime? copia) =>
            new BorradoEmpresaReglas.EstadoEmpresa { IdEmpresa = 7, EsDemo = false, Activa = activa, UltimaCopiaUtc = copia };

        [Theory]
        [InlineData("30000000061")]
        [InlineData("30-00000006-1")]
        [InlineData(" 30 00000006 1 ")]
        public void Confirma_con_el_cuit_con_o_sin_guiones(string escrito)
        {
            Assert.True(BorradoEmpresaReglas.ConfirmacionCoincide(escrito, 30000000061, "Demo Dietética"));
        }

        [Theory]
        [InlineData("Demo Dietética")]
        [InlineData("demo dietética")]
        [InlineData("  Demo   Dietética ")]
        public void Confirma_con_la_razon_social_sin_importar_mayusculas_ni_espacios(string escrito)
        {
            Assert.True(BorradoEmpresaReglas.ConfirmacionCoincide(escrito, 30000000061, "Demo Dietética"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("30000000062")]          // otro CUIT
        [InlineData("3000000006")]           // CUIT incompleto
        [InlineData("Demo Dietetica")]       // sin tilde: no es exactamente la razon social
        [InlineData("Demo")]                 // parte del nombre
        [InlineData("Demo Dietética 30000000061")]  // mezcla: ni CUIT ni razon social
        public void No_confirma_si_no_es_exactamente_el_cuit_o_la_razon_social(string? escrito)
        {
            Assert.False(BorradoEmpresaReglas.ConfirmacionCoincide(escrito!, 30000000061, "Demo Dietética"));
        }

        [Fact]
        public void Cuit_cero_nunca_confirma_por_cuit()
        {
            Assert.False(BorradoEmpresaReglas.ConfirmacionCoincide("0", 0, "Empresa"));
        }

        [Fact]
        public void Una_demo_activa_se_puede_borrar_sin_copia()
        {
            Assert.Empty(BorradoEmpresaReglas.MotivosBloqueo(Demo(), EmpresaSesion, Ahora, Horas));
        }

        [Fact]
        public void Nunca_la_empresa_con_la_que_esta_conectado()
        {
            var demo = Demo();
            demo.IdEmpresa = EmpresaSesion;
            var motivos = BorradoEmpresaReglas.MotivosBloqueo(demo, EmpresaSesion, Ahora, Horas);
            Assert.Contains(motivos, m => m.Contains("conectado"));
        }

        [Fact]
        public void Nunca_la_empresa_propia()
        {
            var demo = Demo();
            demo.EmpresaPropia = true;
            Assert.Contains(BorradoEmpresaReglas.MotivosBloqueo(demo, EmpresaSesion, Ahora, Horas), m => m.Contains("propia"));
        }

        [Fact]
        public void Empresa_inexistente_queda_bloqueada()
        {
            Assert.NotEmpty(BorradoEmpresaReglas.MotivosBloqueo(null!, EmpresaSesion, Ahora, Horas));
            Assert.NotEmpty(BorradoEmpresaReglas.MotivosBloqueo(new BorradoEmpresaReglas.EstadoEmpresa(), EmpresaSesion, Ahora, Horas));
        }

        [Fact]
        public void Una_real_activa_y_sin_copia_tiene_los_dos_motivos()
        {
            var motivos = BorradoEmpresaReglas.MotivosBloqueo(Real(activa: true, copia: null), EmpresaSesion, Ahora, Horas);
            Assert.Equal(2, motivos.Count);
            Assert.Contains(motivos, m => m.Contains("desactivala"));
            Assert.Contains(motivos, m => m.Contains("copia"));
        }

        [Fact]
        public void Una_real_desactivada_con_copia_reciente_se_puede_borrar()
        {
            Assert.Empty(BorradoEmpresaReglas.MotivosBloqueo(Real(activa: false, copia: Ahora.AddHours(-2)), EmpresaSesion, Ahora, Horas));
        }

        [Fact]
        public void Una_real_desactivada_con_copia_vencida_no_se_puede_borrar()
        {
            var motivos = BorradoEmpresaReglas.MotivosBloqueo(Real(activa: false, copia: Ahora.AddHours(-25)), EmpresaSesion, Ahora, Horas);
            Assert.Single(motivos);
            Assert.Contains("copia", motivos[0]);
        }

        [Fact]
        public void Copia_con_fecha_en_el_futuro_no_cuenta()
        {
            Assert.False(BorradoEmpresaReglas.CopiaVigente(Ahora.AddHours(3), Ahora, Horas));
            Assert.True(BorradoEmpresaReglas.CopiaVigente(Ahora.AddSeconds(30), Ahora, Horas));  // reloj apenas desfasado
        }
    }
}
