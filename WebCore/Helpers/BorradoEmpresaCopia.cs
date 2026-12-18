// Arma la copia completa de una empresa antes de borrarla (2026-12-18, ver docs/03-modulos/
// administracion-sistema.md "Borrado de empresas"): un .zip con un archivo .jsonl por tabla (una fila
// JSON por linea, sin claves, hashes ni tokens) y un LEEME.txt con el resumen. Se escribe en un archivo
// temporal (no directo a la respuesta: ASP.NET Core no permite escritura sincronica en Response.Body y
// ZipArchive escribe sincronico) y recien con el zip completo se registra la copia en la base.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WebCore.Helpers
{
    public static class BorradoEmpresaCopia
    {
        // Escribe el zip en "destino" y devuelve las filas copiadas por tabla. No registra nada: eso lo hace
        // quien llama, despues de que el zip quedo completo.
        public static List<DatosPostgres.BorradoEmpresaPg.FilasTabla> EscribirZip(
            DatosPostgres.BorradoEmpresaPg datos, int idEmpresa, string razonSocial, long cuit, Stream destino, DateTime ahoraUtc)
        {
            if (datos == null) throw new ArgumentNullException(nameof(datos));
            if (destino == null) throw new ArgumentNullException(nameof(destino));

            var copiadas = new List<DatosPostgres.BorradoEmpresaPg.FilasTabla>();
            var utf8 = new UTF8Encoding(false);
            using (var zip = new ZipArchive(destino, ZipArchiveMode.Create, leaveOpen: true))
            {
                // Las mismas tablas que borraria (la vista previa), asi la copia cubre exactamente lo que se pierde.
                foreach (var tabla in datos.ContarFilas(idEmpresa))
                {
                    var entrada = zip.CreateEntry(tabla.Tabla + ".jsonl", CompressionLevel.Optimal);
                    long filas;
                    using (var escritor = new StreamWriter(entrada.Open(), utf8))
                    {
                        escritor.NewLine = "\n";
                        filas = datos.RecorrerFilasCopia(idEmpresa, tabla.Tabla, escritor.WriteLine);
                    }
                    copiadas.Add(new DatosPostgres.BorradoEmpresaPg.FilasTabla(tabla.Tabla, filas));
                }

                var leeme = zip.CreateEntry("LEEME.txt", CompressionLevel.Optimal);
                using (var escritor = new StreamWriter(leeme.Open(), utf8))
                {
                    escritor.WriteLine("Copia de los datos de la empresa antes de borrarla (CarniSys).");
                    escritor.WriteLine("Empresa: " + razonSocial + " (id " + idEmpresa + ", CUIT " + cuit + ")");
                    escritor.WriteLine("Fecha (UTC): " + ahoraUtc.ToString("yyyy-MM-dd HH:mm:ss"));
                    escritor.WriteLine();
                    escritor.WriteLine("Un archivo .jsonl por tabla: cada linea es una fila en formato JSON.");
                    escritor.WriteLine("No incluye claves, hashes de contrasenas ni tokens.");
                    escritor.WriteLine("Contiene datos personales (clientes, usuarios): guardala en un lugar seguro.");
                    escritor.WriteLine();
                    foreach (var c in copiadas)
                        escritor.WriteLine(c.Tabla + ": " + c.Filas + " filas");
                }
            }
            return copiadas;
        }

        // Nombre del archivo que baja el navegador: copia-empresa-<id>-<cuit>-AAAAMMDD-HHMM.zip
        public static string NombreArchivo(int idEmpresa, long cuit, DateTime ahoraUtc)
        {
            return "copia-empresa-" + idEmpresa + "-" + cuit + "-" + ahoraUtc.ToString("yyyyMMdd-HHmm") + ".zip";
        }
    }
}
