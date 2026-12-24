// Datos de la edicion de productos en planilla (Productos/Planilla) y lo que manda al guardar.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WebCore.Models
{
    public class ProductosPlanillaVm
    {
        public List<ProductoPlanillaVm> Productos { get; set; } = new();
        // codigo -> nombre de los productos internos que no se muestran.
        public Dictionary<string, string> CodigosReservados { get; set; } = new();
        public List<string> Tipos { get; set; } = new();
        public List<OpcionPlanillaVm> Marcas { get; set; } = new();
        public List<OpcionPlanillaVm> Alicuotas { get; set; } = new();
        public int LargoMaximoNombre { get; set; }
    }

    public class OpcionPlanillaVm
    {
        public int Id { get; set; }
        public string Texto { get; set; } = "";
    }

    // Una fila. Los numeros van como texto con punto decimal: el navegador no los redondea y la pantalla los muestra con coma.
    public class ProductoPlanillaVm
    {
        public int Id { get; set; }
        public string Version { get; set; } = "";
        public string Codigo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Precio { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Marca { get; set; } = "";
        // Nombres del valor actual, por si ya no esta en la lista del combo.
        public string MarcaTexto { get; set; } = "";
        public string Iva { get; set; } = "";
        public string IvaTexto { get; set; } = "";
        public bool Pesable { get; set; }
        public bool Habilitado { get; set; }
        public string Promedio { get; set; } = "";
        public string Punto { get; set; } = "";
        public bool Cierre { get; set; }
        public bool Indep { get; set; }
        public bool Rapido { get; set; }
        public string Maestro { get; set; } = "";
        public string Porc { get; set; } = "";
        public string Desp { get; set; } = "";

        // % de desperdicio mayor a 100 = presentacion: guarda las unidades por caja (Entidades.Corte.EsPresentacion).
        private const decimal DesperdicioMaximo = 100m;

        public static ProductoPlanillaVm Desde(Entidades.ProductoPlanilla p)
        {
            bool esPresentacion = p.PorcentajeHueso > DesperdicioMaximo;
            bool tieneMaestro = !string.IsNullOrEmpty(p.Maestro);
            return new ProductoPlanillaVm
            {
                Id = p.IdCorte,
                Version = Entidades.VersionEdicion.Texto(p.Actualizado),
                Codigo = p.Codigo.ToString(CultureInfo.InvariantCulture),
                Nombre = p.Nombre,
                Precio = Numero(p.Precio, 2),
                Tipo = p.Tipo,
                Marca = p.IdMarca.ToString(CultureInfo.InvariantCulture),
                MarcaTexto = p.Marca,
                Iva = p.IdAlicuotaIva.ToString(CultureInfo.InvariantCulture),
                IvaTexto = p.IdAlicuotaIva == 0 ? "" : p.AlicuotaIva.ToString("0.##", CultureInfo.GetCultureInfo("es-AR")) + " %",
                Pesable = p.Pesable,
                Habilitado = p.Habilitado,
                Promedio = Numero(p.Promedio, 3),
                Punto = p.PuntoStock.ToString(CultureInfo.InvariantCulture),
                Cierre = p.EnCierreStock,
                Indep = p.Independiente,
                Rapido = p.IngresoRapido,
                Maestro = p.Maestro,
                Porc = !tieneMaestro ? "" : esPresentacion
                    ? "Presentación x " + ((DesperdicioMaximo + p.PorcentajeHueso) / 100m).ToString("0.##", CultureInfo.GetCultureInfo("es-AR"))
                    : p.Porcentaje.ToString("0.##", CultureInfo.GetCultureInfo("es-AR")),
                Desp = !tieneMaestro || esPresentacion ? "" : p.PorcentajeHueso.ToString("0.##", CultureInfo.GetCultureInfo("es-AR"))
            };
        }

        private static string Numero(decimal valor, int decimales) =>
            Math.Round(valor, decimales, MidpointRounding.AwayFromZero).ToString("F" + decimales, CultureInfo.InvariantCulture);
    }

    // Lo que manda la pantalla por producto: solo los datos que se cambiaron; null = no se toco.
    public class CambioPlanillaVm
    {
        // Hasta 15 cifras: entra en bigint y en double sin perder ninguna.
        private static readonly Regex Entero = new Regex(@"^[0-9]{1,15}$", RegexOptions.CultureInvariant);
        private static readonly Regex Importe = new Regex(@"^[0-9]{1,12}(\.[0-9]{1,2})?$", RegexOptions.CultureInvariant);
        private static readonly Regex Decimal3 = new Regex(@"^[0-9]{1,9}(\.[0-9]{1,3})?$", RegexOptions.CultureInvariant);

        public int Id { get; set; }
        public string? Version { get; set; }
        public string? Codigo { get; set; }
        public string? Nombre { get; set; }
        public string? Precio { get; set; }
        public string? Tipo { get; set; }
        public string? Marca { get; set; }
        public string? Iva { get; set; }
        public bool? Pesable { get; set; }
        public bool? Habilitado { get; set; }
        public string? Promedio { get; set; }
        public string? Punto { get; set; }
        public bool? Cierre { get; set; }
        public bool? Indep { get; set; }
        public bool? Rapido { get; set; }

        // Pasa los textos a numeros. Lo que no tiene el formato esperado va a `errores`.
        public Entidades.CambioProductoPlanilla ACambio(List<Entidades.ErrorPlanilla> errores)
        {
            decimal? Leer(string? texto, Regex formato, string campo, string mensaje)
            {
                if (texto == null) return null;
                if (formato.IsMatch(texto) && decimal.TryParse(texto, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)) return valor;
                errores.Add(new Entidades.ErrorPlanilla { IdCorte = Id, Campo = campo, Mensaje = mensaje });
                return null;
            }

            int? LeerEntero(string? texto, string campo, string mensaje)
            {
                var valor = Leer(texto, Entero, campo, mensaje);
                if (valor <= int.MaxValue) return (int)valor;
                if (valor != null) errores.Add(new Entidades.ErrorPlanilla { IdCorte = Id, Campo = campo, Mensaje = mensaje });
                return null;
            }

            return new Entidades.CambioProductoPlanilla
            {
                IdCorte = Id,
                Version = Entidades.VersionEdicion.DesdeTexto(Version),
                Codigo = (long?)Leer(Codigo, Entero, "codigo", "El código tiene que ser un número entero positivo, de hasta 15 cifras."),
                Nombre = Nombre,
                Precio = Leer(Precio, Importe, "precio", "El precio no es válido: solo números, con hasta 2 decimales."),
                Tipo = Tipo,
                IdMarca = LeerEntero(Marca, "marca", "La marca elegida no es válida."),
                IdAlicuotaIva = LeerEntero(Iva, "iva", "La alícuota de IVA elegida no es válida."),
                Pesable = Pesable,
                Habilitado = Habilitado,
                Promedio = Leer(Promedio, Decimal3, "promedio", "El promedio no es válido: solo números, con hasta 3 decimales."),
                PuntoStock = LeerEntero(Punto, "punto", "El punto de stock tiene que ser un número entero."),
                EnCierreStock = Cierre,
                Independiente = Indep,
                IngresoRapido = Rapido
            };
        }
    }
}
