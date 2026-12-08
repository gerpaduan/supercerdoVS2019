// Tests del valor de la cookie "ultimo usuario" del login desde el celular (Helpers/LoginCelularCookies.cs,
// docs/DECISIONS.md 2026-12-08 "Login desde el celular: huella automatica y ultimo usuario"). La cookie viene
// del navegador: un valor raro no debe llegar a la pantalla ni al POST del login.
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    public class LoginCelularCookiesTests
    {
        [Theory]
        [InlineData("ger")]
        [InlineData("juan.perez@gmail.com")]
        [InlineData("germán")]
        public void UsuarioNormal_EsValido(string usuario)
        {
            Assert.True(LoginCelularCookies.EsUsuarioValido(usuario));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("juan perez")]
        [InlineData("ger\r\nSet-Cookie")]
        [InlineData("ger\t")]
        public void VacioEspaciosOControl_NoEsValido(string? usuario)
        {
            Assert.False(LoginCelularCookies.EsUsuarioValido(usuario));
        }

        [Fact]
        public void LargoMaximo_EsElLimite()
        {
            Assert.True(LoginCelularCookies.EsUsuarioValido(new string('a', LoginCelularCookies.LargoMaximoUsuario)));
            Assert.False(LoginCelularCookies.EsUsuarioValido(new string('a', LoginCelularCookies.LargoMaximoUsuario + 1)));
        }
    }
}
