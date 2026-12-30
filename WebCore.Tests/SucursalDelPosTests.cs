// Control de sucursal al guardar un punto de expendio (2026-12-30, docs/DECISIONS.md "Sucursal siempre a la vista").
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    public class SucursalDelPosTests
    {
        [Theory]
        [InlineData(3, 3, true)]    // misma sucursal
        [InlineData(3, 7, false)]   // la cambiaron con la pantalla abierta
        [InlineData(3, 0, false)]   // el usuario quedo sin sucursal
        [InlineData(0, 7, true)]    // pagina abierta desde antes de publicar: no manda el dato
        public void Coincide(int delPos, int delUsuario, bool esperado)
            => Assert.Equal(esperado, SucursalDelPos.Coincide(delPos, delUsuario));

        [Fact]
        public void Mensaje_NombraLasDosSucursales()
            => Assert.Equal(
                "Este punto de expendio es de San Martín, pero tu usuario ahora está en Centro. Volvé a San Martín para guardarlo.",
                SucursalDelPos.MensajeCambio("San Martín", " Centro "));

        [Fact]
        public void Mensaje_SinNombres_NoDejaHuecos()
            => Assert.Equal(
                "Este punto de expendio es de otra sucursal, pero tu usuario ahora está en otra sucursal. Volvé a otra sucursal para guardarlo.",
                SucursalDelPos.MensajeCambio(null, ""));
    }
}
