// Arma y guarda el registro de una advertencia de tara de balanza que manda el POS (Ventas y Expendios). Compartido por
// VentasController.RegistrarTaraBalanzaPOS y PuntosExpendioController.RegistrarTaraBalanzaPOS para no duplicar la
// validacion. Ver docs/DECISIONS.md "Taras de balanza". Re-resuelve cada producto por codigo con el precio del servidor;
// lineas con codigo desconocido se descartan (la advertencia igual se guarda). Los campos del modelo 2026-12-07 (negativo,
// cruces) se llenan con valores neutros: la hora de la advertencia va como horanegativo/horafin y la del evento como horatara.
using System;
using System.Globalization;
using System.Linq;
using Utilidades;

namespace WebCore.Services
{
    public static class TaraBalanzaRegistroService
    {
        // pantalla: Entidades.TaraBalanzaEpisodio.PantallaVenta / PantallaExpendio (la fija el controller, no el navegador).
        // resolverCorte: busca el producto por codigo dentro de la empresa de la sesion (null si no existe).
        // Devuelve el id guardado (0 si era un reenvio). ArgumentException si los datos no son validos.
        public static int Registrar(WebCore.Models.DTO.TaraBalanzaRequest request, string pantalla, Entidades.Usuario usuarioSesion,
            Entidades.Usuario operador, Func<long, Entidades.Corte?> resolverCorte, IEmpresaContext empresa)
        {
            if (request == null) throw new ArgumentException("Pedido vacio.");

            var episodio = new Entidades.TaraBalanzaEpisodio
            {
                IdSucursal = usuarioSesion.IdSucursal,
                IdOperador = operador.Id,
                IdUsuarioSesion = usuarioSesion.Id,
                Pantalla = pantalla,
                PosInstanceId = string.IsNullOrWhiteSpace(request.PosInstanceId) ? null : request.PosInstanceId.Trim(),
                IdEpisodio = request.IdEpisodio,
                Tipo = (request.Tipo ?? "").Trim().ToUpperInvariant(),
                MotivoCierre = (request.MotivoCierre ?? "").Trim().ToUpperInvariant(),
                Confirmacion = string.IsNullOrWhiteSpace(request.Confirmacion) ? null : request.Confirmacion.Trim().ToUpperInvariant(),
                TaraKg = request.TaraKg,
                TaraObservada = true,
                NegativoMaxKg = 0m,
                CortadaAntes = false,
                TaraBorrada = false,
                Cruces = 0,
                SegundosDesdeTara = request.SegundosDesdeEvento.HasValue
                    ? request.SegundosDesdeEvento.Value + request.SegundosDesdeAdvertencia
                    : (double?)null,
                SegundosDesdeNegativo = request.SegundosDesdeAdvertencia,
                SegundosDesdePrimerCruce = null,
                SegundosDesdeFin = 0
            };

            // El tope de lineas se valida en Negocio; aca se corta antes para no buscar cientos de productos.
            foreach (var linea in (request.Lineas ?? new()).Take(Negocio.TaraBalanza.MaximoLineas + 1))
            {
                if (!long.TryParse((linea.Codigo ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long codigo)) continue;
                var corte = resolverCorte(codigo);
                if (corte == null) continue;

                episodio.Lineas.Add(new Entidades.TaraBalanzaLinea
                {
                    Estado = (linea.Estado ?? "").Trim().ToUpperInvariant(),
                    IdCorte = corte.IdCorte,
                    Codigo = corte.codigo.ToString(CultureInfo.InvariantCulture),
                    Producto = corte.CorteDesc ?? "",
                    PrecioKg = (decimal)corte.PrecioKg,
                    CantKg = linea.Kg,
                    // En Expendios no hay venta en curso: el clientid no aplica.
                    // TODO(claude): enlazar las lineas de Expendios con su idexpendio (hoy quedan solo por operador,
                    // sucursal y hora); el POS de Expendios no tiene un identificador previo al guardado como el clientid.
                    ClientId = pantalla == Entidades.TaraBalanzaEpisodio.PantallaVenta ? linea.ClientId : null,
                    SegundosAtras = linea.SegundosAtras
                });
            }

            return WebCore.Infrastructure.NegocioFactory.CrearTaraBalanza(empresa).Registrar(episodio);
        }
    }
}
