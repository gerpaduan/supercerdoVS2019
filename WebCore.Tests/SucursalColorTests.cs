using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Color por sucursal (2026-12-30, docs/DECISIONS.md): cuando va color, y que el catalogo, los estilos y los dos scripts de base digan lo mismo.
    public class SucursalColorTests
    {
        private static Entidades.Sucursal Suc(int id, string? color) => new Entidades.Sucursal { IdSucursal = id, SucursalNombre = "S" + id, Color = color };

        [Fact]
        public void ConDosSucursales_CadaUnaLlevaSuColor()
        {
            var sucursales = new List<Entidades.Sucursal> { Suc(1, "violet"), Suc(2, "teal") };
            Assert.Equal("con-color sucursal-color-teal", SucursalColorVista.Clase(sucursales, 2));
            Assert.Equal("con-color sucursal-color-violet", SucursalColorVista.Clase(sucursales, 1));
        }

        [Fact]
        public void ConUnaSolaSucursal_QuedaNeutraAunqueTengaColor() =>
            Assert.Equal("", SucursalColorVista.Clase(new[] { Suc(1, "teal") }, 1));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("rojo")]
        [InlineData("teal\" onclick=\"x")]
        public void SinColorOConUnoDesconocido_QuedaNeutra(string? color) =>
            Assert.Equal("", SucursalColorVista.Clase(new[] { Suc(1, color), Suc(2, "teal") }, 1));

        [Fact]
        public void SinListaOSinEsaSucursal_QuedaNeutra()
        {
            Assert.Equal("", SucursalColorVista.Clase(null, 1));
            Assert.Equal("", SucursalColorVista.Clase(new[] { Suc(1, "blue"), Suc(2, "teal") }, 9));
        }

        [Fact]
        public void ElCatalogoNoRepite()
        {
            Assert.Equal(8, Entidades.ColorSucursal.Todos.Select(c => c.Codigo).Distinct().Count());
            Assert.Equal(8, Entidades.ColorSucursal.Todos.Select(c => c.Nombre).Distinct().Count());
        }

        [Fact]
        public void CadaColorTieneSuTono_YSeLeeElNombreEnBlanco()
        {
            var css = Leer("WebCore", "wwwroot", "Content", "css", "sucursal-color.css");
            var tonos = Regex.Matches(css, @"\.sucursal-color-(\w+)\s*\{ --sucursal-color: #([0-9a-f]{6}); \}")
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            Assert.Equal(Entidades.ColorSucursal.Todos.Select(c => c.Codigo).OrderBy(c => c), tonos.Keys.OrderBy(c => c));
            Assert.Equal(8, tonos.Values.Distinct().Count());
            foreach (var tono in tonos) Assert.True(ContrasteConBlanco(tono.Value) >= 4.5, tono.Key + " no llega a 4,5 de contraste");
        }

        [Theory]
        [InlineData("DatosPostgres", "DB-Migrations", "20261231b-Alter_sucursal_add_color.sql", @"\('(\w+)', (\d)\)")]
        [InlineData("Datos", "DB-Procedures", "20261230-Alter_Sucursal_add_Color.sql", @"SELECT '(\w+)'(?: AS color)?, (\d)")]
        public void LosScriptsRepartenLosMismosColoresEnElMismoOrden(string proyecto, string carpeta, string archivo, string patron)
        {
            var paleta = Regex.Matches(Leer(proyecto, carpeta, archivo), patron).OrderBy(m => int.Parse(m.Groups[2].Value)).Select(m => m.Groups[1].Value);
            Assert.Equal(Entidades.ColorSucursal.Todos.Select(c => c.Codigo), paleta);
        }

        // Contraste WCAG contra blanco.
        private static double ContrasteConBlanco(string hex)
        {
            double Canal(int i)
            {
                double v = System.Convert.ToInt32(hex.Substring(i, 2), 16) / 255.0;
                return v <= 0.03928 ? v / 12.92 : System.Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 1.05 / (0.2126 * Canal(0) + 0.7152 * Canal(2) + 0.0722 * Canal(4) + 0.05);
        }

        private static string Leer(params string[] ruta)
        {
            var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "DatosPostgres", "DB-Migrations"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return File.ReadAllText(Path.Combine(new[] { dir!.FullName }.Concat(ruta).ToArray()));
        }
    }
}
