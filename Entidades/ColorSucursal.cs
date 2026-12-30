using System;
using System.Collections.Generic;
using System.Linq;

namespace Entidades
{
    // Colores que puede tener la etiqueta de una sucursal (2026-12-30, docs/DECISIONS.md "Color por sucursal"). La base guarda el Codigo; el tono vive en
    // WebCore/wwwroot/Content/css/sucursal-color.css (.sucursal-color-<codigo>). Lista cerrada a proposito: con todos se lee el nombre en blanco, y no
    // hay rojo ni ambar porque ya significan alerta y "sin sucursal". El orden es el de reparto: los scripts de base repiten la misma lista.
    public sealed class ColorSucursal
    {
        public string Codigo { get; }
        public string Nombre { get; }

        private ColorSucursal(string codigo, string nombre)
        {
            Codigo = codigo;
            Nombre = nombre;
        }

        public static readonly IReadOnlyList<ColorSucursal> Todos = new[]
        {
            new ColorSucursal("teal", "Verde azulado"),
            new ColorSucursal("violet", "Violeta"),
            new ColorSucursal("blue", "Azul"),
            new ColorSucursal("fuchsia", "Fucsia"),
            new ColorSucursal("cyan", "Celeste"),
            new ColorSucursal("green", "Verde"),
            new ColorSucursal("brown", "Marrón"),
            new ColorSucursal("olive", "Oliva")
        };

        // El color de ese codigo, o null si no existe (tambien con null, vacio o un valor viejo de la base).
        public static ColorSucursal Buscar(string codigo)
        {
            return Todos.FirstOrDefault(c => string.Equals(c.Codigo, codigo, StringComparison.Ordinal));
        }
    }
}
