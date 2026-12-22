using System;
using System.IO;
using Xunit;

namespace WebCore.Tests
{
    // Balance Economico: un pago de compra hecho desde la caja no puede contarse tambien como gasto (la compra ya se
    // resta en "Compras"). No hay tests contra una base para CierreCaja, asi que se cuida el filtro en el SQL de los
    // dos motores. Ver docs/DECISIONS.md (2026-12-22 c).
    public class GastosBalanceSinComprasTests
    {
        [Theory]
        [InlineData("DatosPostgres/CierreCajaPg.cs")]
        [InlineData("Datos/CierreCaja.cs")]
        public void GastosDelBalance_ExcluyenLosEgresosLigadosAUnaCompra(string archivo)
        {
            string fuente = File.ReadAllText(Path.Combine(RaizRepo(), archivo));
            int inicio = fuente.IndexOf("public DataTable obtenerGastosAgrupadosBalance(", StringComparison.Ordinal);
            Assert.True(inicio >= 0, "No se encontro obtenerGastosAgrupadosBalance en " + archivo);
            int fin = fuente.IndexOf("\";", inicio, StringComparison.Ordinal);
            Assert.True(fin > inicio, "No se encontro el fin de la consulta en " + archivo);

            Assert.Contains("AND ec.idcompra IS NULL", fuente.Substring(inicio, fin - inicio), StringComparison.OrdinalIgnoreCase);
        }

        // Sube desde la carpeta de salida hasta la que contiene los dos proyectos de datos.
        private static string RaizRepo()
        {
            for (var carpeta = new DirectoryInfo(AppContext.BaseDirectory); carpeta != null; carpeta = carpeta.Parent)
                if (Directory.Exists(Path.Combine(carpeta.FullName, "DatosPostgres")) && Directory.Exists(Path.Combine(carpeta.FullName, "Datos")))
                    return carpeta.FullName;
            throw new DirectoryNotFoundException("No se encontro la raiz del repo desde " + AppContext.BaseDirectory);
        }
    }
}
