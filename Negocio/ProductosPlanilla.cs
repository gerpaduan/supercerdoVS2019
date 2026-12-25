// Reglas de la edicion de productos en planilla (docs/DECISIONS.md 2026-12-24 (h)). Logica pura: que productos se muestran y que se
// controla al guardar. La pantalla repite estos controles para avisar antes (productos-planilla.js), pero los que valen son estos.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Negocio
{
    public static class ProductosPlanilla
    {
        public const int LargoMaximoNombre = 50;

        // Tipo con el que el alta de empresa crea el producto generico del POS (SystemAdministrationPg).
        private const string TipoProductoGenerico = "Producto Generico";

        // Quedan afuera los productos internos: codigo 0 (media res, el stock la busca por ese codigo), negativos (ajustes) y el
        // generico del POS, que se busca por el codigo de barras configurado.
        public static bool SeEdita(Entidades.ProductoPlanilla producto) =>
            producto.Codigo >= 1 && !string.Equals((producto.Tipo ?? "").Trim(), TipoProductoGenerico, StringComparison.OrdinalIgnoreCase);

        // productos = todos los de la empresa como estan ahora. Completa el porcentaje de IVA de los cambios y recorta nombre y tipo.
        // Devuelve los errores; vacia = se puede guardar.
        public static List<Entidades.ErrorPlanilla> Validar(IEnumerable<Entidades.ProductoPlanilla> productos,
            IEnumerable<Entidades.CambioProductoPlanilla> cambios, Entidades.OpcionesPlanilla opciones)
        {
            var errores = new List<Entidades.ErrorPlanilla>();
            var porId = productos.ToDictionary(p => p.IdCorte);
            var codigoFinal = porId.Values.ToDictionary(p => p.IdCorte, p => p.Codigo);
            var nombreFinal = porId.Values.ToDictionary(p => p.IdCorte, p => p.Nombre);
            var vistos = new HashSet<int>();

            foreach (var cambio in cambios)
            {
                void Error(string campo, string mensaje) =>
                    errores.Add(new Entidades.ErrorPlanilla { IdCorte = cambio.IdCorte, Campo = campo, Mensaje = mensaje });

                if (!porId.TryGetValue(cambio.IdCorte, out var actual) || !SeEdita(actual))
                {
                    Error("codigo", "Uno de los productos ya no existe o no se puede modificar desde la planilla.");
                    continue;
                }
                if (!vistos.Add(cambio.IdCorte))
                {
                    Error("codigo", actual.Nombre + ": llegó repetido. Recargá la planilla y volvé a intentar.");
                    continue;
                }

                if (cambio.Nombre != null)
                {
                    cambio.Nombre = cambio.Nombre.Trim();
                    if (cambio.Nombre.Length == 0) Error("nombre", "Código " + actual.Codigo + ": falta el nombre.");
                    else if (cambio.Nombre.Length > LargoMaximoNombre) Error("nombre", cambio.Nombre + ": el nombre pasa las " + LargoMaximoNombre + " letras.");
                    else nombreFinal[cambio.IdCorte] = cambio.Nombre;
                }
                string nombre = nombreFinal[cambio.IdCorte];

                if (cambio.Codigo.HasValue)
                {
                    codigoFinal[cambio.IdCorte] = cambio.Codigo.Value;
                    if (cambio.Codigo.Value < 1) Error("codigo", nombre + ": el código no puede ser menor a 1.");
                }
                if (cambio.Precio < 0) Error("precio", nombre + ": el precio no puede ser negativo.");
                if (cambio.Promedio < 0) Error("promedio", nombre + ": el promedio no puede ser negativo.");
                if (cambio.PuntoStock < 0) Error("punto", nombre + ": el punto de stock no puede ser negativo.");

                if (cambio.Tipo != null)
                {
                    // Se guarda como esta escrito en la lista de tipos: otras pantallas lo comparan por texto.
                    string tipo = opciones.Tipos.FirstOrDefault(t => string.Equals(t.Trim(), cambio.Tipo.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (tipo == null || string.Equals(tipo.Trim(), TipoProductoGenerico, StringComparison.OrdinalIgnoreCase))
                        Error("tipo", nombre + ": el tipo elegido no está disponible.");
                    else cambio.Tipo = tipo;
                }
                // Donde se lleva el stock, igual que en la ficha (Entidades.LugarDelStock, docs/DECISIONS.md 2026-12-25 (d)). Lo que se
                // pide y no puede ser se avisa; lo que ya venia mal se corrige al guardar cualquier otro dato.
                bool pedido = cambio.Independiente ?? actual.Independiente;
                bool propio = Entidades.LugarDelStock.EsPropio(actual.IdCorteMaestro > 0, actual.EsPresentacion, pedido);
                if (cambio.Independiente.HasValue && propio != pedido)
                    Error("indep", propio
                        ? nombre + ": no sale de otro producto, así que siempre lleva su propio stock. Para que no aparezca en el cierre, apagá En cierre stock."
                        : nombre + ": es una presentación de " + actual.Maestro + ", así que su stock se lleva ahí.");
                else if (cambio.EnCierreStock == true && !propio)
                    Error("cierre", nombre + ": su stock se cuenta en " + actual.Maestro + ", por eso no puede ir aparte en el cierre de stock."
                        + (actual.EsPresentacion ? "" : " Para contarlo aparte, prendé Stock propio."));
                else
                {
                    if (propio != actual.Independiente) cambio.Independiente = propio;
                    if (!propio && actual.EnCierreStock) cambio.EnCierreStock = false;
                }

                if (cambio.IdMarca.HasValue && cambio.IdMarca.Value != 0 && !opciones.Marcas.Contains(cambio.IdMarca.Value))
                    Error("marca", nombre + ": la marca elegida no está disponible.");
                if (cambio.IdAlicuotaIva.HasValue)
                {
                    if (opciones.Alicuotas.TryGetValue(cambio.IdAlicuotaIva.Value, out var porcentaje)) cambio.AlicuotaIva = porcentaje;
                    else Error("iva", nombre + ": la alícuota de IVA elegida no está disponible.");
                }
            }

            // Codigos repetidos, contra TODOS los productos de la empresa y con los cambios ya aplicados: incluye deshabilitados y el
            // generico, y permite intercambiar el codigo de dos productos en un mismo guardado.
            foreach (var grupo in codigoFinal.Where(c => c.Value >= 1).GroupBy(c => c.Value).Where(g => g.Count() > 1))
                foreach (var repetido in grupo)
                {
                    string otros = string.Join(", ", grupo.Where(o => o.Key != repetido.Key).Select(o => nombreFinal[o.Key]));
                    errores.Add(new Entidades.ErrorPlanilla
                    {
                        IdCorte = repetido.Key,
                        Campo = "codigo",
                        Mensaje = "Código " + grupo.Key + " repetido: " + nombreFinal[repetido.Key] + " (también lo tiene " + otros + ")."
                    });
                }

            return errores;
        }
    }
}
