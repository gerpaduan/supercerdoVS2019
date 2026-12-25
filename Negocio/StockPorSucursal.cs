using System;
using System.Collections.Generic;
using System.Linq;

namespace Negocio
{
    // Guarda lo que un producto tiene por sucursal: punto de stock y donde se lleva el stock. El producto trae lo general; solo se
    // escribe lo que cambia. La usa la ficha (Productos/AddOrEdit) despues de guardar el producto. Ver docs/DECISIONS.md (2026-12-25 (j)).
    public class StockPorSucursal
    {
        private readonly CortePuntoStockSucursal _puntos;
        private readonly CorteJerarquiaSucursal _excepciones;

        public StockPorSucursal(CortePuntoStockSucursal puntos, CorteJerarquiaSucursal excepciones)
        {
            _puntos = puntos ?? throw new ArgumentNullException(nameof(puntos));
            _excepciones = excepciones ?? throw new ArgumentNullException(nameof(excepciones));
        }

        // producto: ya guardado y con Entidades.LugarDelStock aplicado. filas: vacia si todas las sucursales usan lo general.
        public void Guardar(int idEmpresa, Entidades.Corte producto, bool esAlta, IReadOnlyCollection<Entidades.StockSucursal> filas)
        {
            bool tieneMaestro = producto.CorteMaestro != null && producto.CorteMaestro.IdCorte > 0;

            // Punto de stock. En el alta todas arrancan con el general y despues se escriben las distintas.
            if (esAlta)
                _puntos.CrearParaTodasLasSucursales(idEmpresa, producto.IdCorte, producto.PuntoStock);

            // Donde el stock se cuenta en el maestro el punto no se ve: se deja el que tenia.
            var puntos = filas
                .Where(f => Entidades.LugarDelStock.EsPropio(tieneMaestro, producto.Presentacion, f.Independiente))
                .Where(f => f.PuntoStock != (esAlta ? producto.PuntoStock : f.PuntoStockAlAbrir))
                .Select(f => (idSucursal: f.IdSucursal, puntoStock: f.PuntoStock))
                .ToList();
            if (puntos.Count > 0)
                _puntos.GuardarPuntosStockLote(idEmpresa, producto.IdCorte, puntos);

            GuardarExcepciones(idEmpresa, producto, tieneMaestro && !producto.Presentacion, filas);
        }

        // Deja una excepcion solo en las sucursales distintas del producto. Sin maestro o como presentacion no lleva ninguna. Las que quedan
        // iguales se borran: una excepcion corta la relacion con el maestro aunque los valores coincidan.
        private void GuardarExcepciones(int idEmpresa, Entidades.Corte producto, bool llevaExcepciones, IReadOnlyCollection<Entidades.StockSucursal> filas)
        {
            var guardadas = _excepciones.ListarExcepcionesPorCorte(idEmpresa, producto.IdCorte);

            // Una sucursal que no vino en la ficha conserva lo que tenia guardado.
            var pedidas = guardadas.ToDictionary(g => g.Key, g => g.Value);
            foreach (var fila in filas)
                pedidas[fila.IdSucursal] = (fila.Independiente, Entidades.LugarDelStock.EnCierre(fila.Independiente, fila.EnCierreStock));

            foreach (var pedida in pedidas)
            {
                bool estaba = guardadas.TryGetValue(pedida.Key, out var guardada);
                if (!llevaExcepciones || Entidades.LugarDelStock.IgualQueElProducto(producto, pedida.Value.independiente, pedida.Value.enCierreStock))
                {
                    if (estaba)
                        _excepciones.QuitarExcepcion(idEmpresa, producto.IdCorte, pedida.Key);
                }
                else if (!estaba || !guardada.Equals(pedida.Value))
                    _excepciones.GuardarExcepcion(idEmpresa, producto.IdCorte, pedida.Key, pedida.Value.independiente, pedida.Value.enCierreStock);
            }
        }
    }
}
