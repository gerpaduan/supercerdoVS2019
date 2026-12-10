using System;
using System.Collections.Generic;
using System.Linq;

namespace Negocio
{
    // Reglas de las taras de balanza que registra el POS (ver docs/DECISIONS.md "Taras de balanza"): valida lo que manda el
    // navegador (no se confia en el: topes de pesos, duraciones y cantidad de lineas), calcula importes y diferencias con el
    // precio del servidor y guarda. Solo Postgres (no hay repositorio SQL Server). Los umbrales del detector viven en la
    // configuracion de WebCore (BalanzaTaraSettings); aca solo hay topes de sanidad.
    public class TaraBalanza
    {
        // Topes de sanidad de lo que informa el navegador.
        public const decimal MaximoKg = 1000m;
        public const int MaximoLineas = 100;
        public const double MaximoSegundosAtras = 24 * 60 * 60;
        public const int LargoMaximoComentario = 500;

        private static readonly HashSet<string> Tipos = new HashSet<string>
        {
            Entidades.TaraBalanzaEpisodio.TipoTaraVentaAnterior,
            Entidades.TaraBalanzaEpisodio.TipoTaraConsumida,
            Entidades.TaraBalanzaEpisodio.TipoTaraRepetida,
            Entidades.TaraBalanzaEpisodio.TipoTaraVencida
        };

        private static readonly HashSet<string> Motivos = new HashSet<string>
        {
            Entidades.TaraBalanzaEpisodio.MotivoConfirmada,
            Entidades.TaraBalanzaEpisodio.MotivoDescartada,
            Entidades.TaraBalanzaEpisodio.MotivoCierrePestana
        };

        private readonly Contratos.ITaraBalanzaRepository oTaraD;

        public TaraBalanza(Contratos.ITaraBalanzaRepository repositorio)
        {
            oTaraD = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        }

        // Completa los calculos de una linea con el precio del servidor:
        //  - importe = kg cobrados * precio
        //  - kg real posible = kg cobrados + tara (lo que habia en el plato si la tara era un producto retirado)
        //  - diferencia = tara * precio (lo que se dejo de cobrar)
        // Redondeo: kg a 3 decimales y pesos a 2, alejandose del cero (mismo criterio que el resto del POS).
        public static void CalcularLinea(Entidades.TaraBalanzaLinea linea, decimal taraKg)
        {
            if (linea == null) throw new ArgumentNullException(nameof(linea));
            decimal tara = Math.Round(Math.Max(0m, taraKg), 3, MidpointRounding.AwayFromZero);
            linea.CantKg = Math.Round(linea.CantKg, 3, MidpointRounding.AwayFromZero);
            linea.PrecioKg = Math.Round(linea.PrecioKg, 2, MidpointRounding.AwayFromZero);
            linea.Importe = Math.Round(linea.CantKg * linea.PrecioKg, 2, MidpointRounding.AwayFromZero);
            linea.KgRealPosible = linea.CantKg + tara;
            linea.Diferencia = Math.Round(tara * linea.PrecioKg, 2, MidpointRounding.AwayFromZero);
        }

        // Valida y normaliza el episodio (lineas ya con producto/precio resueltos por el servidor), calcula importes y
        // guarda. Devuelve el id (0 si era un reenvio ya guardado). ArgumentException si los datos no son validos.
        public int Registrar(Entidades.TaraBalanzaEpisodio episodio)
        {
            if (episodio == null) throw new ArgumentNullException(nameof(episodio));
            if (episodio.IdEpisodio == Guid.Empty) throw new ArgumentException("Falta el identificador del episodio.", nameof(episodio));
            if (episodio.IdSucursal <= 0 || episodio.IdOperador <= 0 || episodio.IdUsuarioSesion <= 0)
                throw new ArgumentException("Falta sucursal u operador.", nameof(episodio));
            if (episodio.Pantalla != Entidades.TaraBalanzaEpisodio.PantallaVenta && episodio.Pantalla != Entidades.TaraBalanzaEpisodio.PantallaExpendio)
                throw new ArgumentException("Pantalla desconocida.", nameof(episodio));
            if (!Tipos.Contains(episodio.Tipo ?? "")) throw new ArgumentException("Tipo de episodio desconocido.", nameof(episodio));
            if (!Motivos.Contains(episodio.MotivoCierre ?? "")) throw new ArgumentException("Motivo de cierre desconocido.", nameof(episodio));
            // Solo una advertencia confirmada dice como se confirmo (Espacio o boton); las demas no llevan confirmacion ni lineas.
            bool confirmada = episodio.MotivoCierre == Entidades.TaraBalanzaEpisodio.MotivoConfirmada;
            if (confirmada)
            {
                if (episodio.Confirmacion != Entidades.TaraBalanzaEpisodio.ConfirmacionEspacio && episodio.Confirmacion != Entidades.TaraBalanzaEpisodio.ConfirmacionBoton)
                    throw new ArgumentException("Confirmacion desconocida.", nameof(episodio));
            }
            else
            {
                episodio.Confirmacion = null;
            }
            if (!KgValido(episodio.TaraKg) || !KgValido(episodio.NegativoMaxKg))
                throw new ArgumentException("Tara o negativo fuera de rango.", nameof(episodio));
            if (episodio.Cruces < 0 || episodio.Cruces > 10000) throw new ArgumentException("Cantidad de cruces fuera de rango.", nameof(episodio));
            if (!SegundosValidos(episodio.SegundosDesdeNegativo) || !SegundosValidos(episodio.SegundosDesdeFin)
                || (episodio.SegundosDesdeTara.HasValue && !SegundosValidos(episodio.SegundosDesdeTara.Value))
                || (episodio.SegundosDesdePrimerCruce.HasValue && !SegundosValidos(episodio.SegundosDesdePrimerCruce.Value)))
                throw new ArgumentException("Duraciones fuera de rango.", nameof(episodio));

            var lineas = episodio.Lineas ?? new List<Entidades.TaraBalanzaLinea>();
            if (lineas.Count > MaximoLineas) throw new ArgumentException("Demasiadas lineas en el episodio.", nameof(episodio));
            if (!confirmada && lineas.Count > 0) throw new ArgumentException("Solo una advertencia confirmada lleva lineas.", nameof(episodio));
            foreach (var linea in lineas)
            {
                if (linea.Estado != Entidades.TaraBalanzaLinea.EstadoConfirmada)
                    throw new ArgumentException("Estado de linea desconocido.", nameof(episodio));
                if (!(linea.CantKg > 0m) || linea.CantKg > MaximoKg || linea.PrecioKg < 0m)
                    throw new ArgumentException("Cantidad o precio de linea fuera de rango.", nameof(episodio));
                if (!SegundosValidos(linea.SegundosAtras)) throw new ArgumentException("Hora de linea fuera de rango.", nameof(episodio));
                CalcularLinea(linea, episodio.TaraKg);
            }

            episodio.TaraKg = Math.Round(episodio.TaraKg, 3, MidpointRounding.AwayFromZero);
            episodio.NegativoMaxKg = Math.Round(episodio.NegativoMaxKg, 3, MidpointRounding.AwayFromZero);
            episodio.CantLineas = lineas.Count;
            episodio.Importe = lineas.Sum(l => l.Importe);
            episodio.Diferencia = lineas.Sum(l => l.Diferencia);
            episodio.Lineas = lineas;
            return oTaraD.Registrar(episodio);
        }

        public List<Entidades.TaraBalanzaEpisodio> ListarPorRango(DateTime desde, DateTime hasta)
        {
            return oTaraD.ListarPorRango(desde, hasta);
        }

        public Entidades.TaraBalanzaEpisodio Obtener(int id)
        {
            return id > 0 ? oTaraD.Obtener(id) : null;
        }

        public List<Entidades.TaraBalanzaLinea> ListarLineasConVenta(IReadOnlyCollection<int> idsVenta)
        {
            return oTaraD.ListarLineasConVenta(idsVenta);
        }

        // Revision del admin: JUSTIFICADA, SOSPECHOSA o null (volver a "sin revisar"). Comentario recortado al largo maximo.
        public bool Revisar(int id, string revision, string comentario, int idUsuario)
        {
            string valor = string.IsNullOrWhiteSpace(revision) ? null : revision.Trim().ToUpperInvariant();
            if (valor != null && valor != Entidades.TaraBalanzaEpisodio.RevisionJustificada && valor != Entidades.TaraBalanzaEpisodio.RevisionSospechosa)
                throw new ArgumentException("Revision desconocida.", nameof(revision));
            string texto = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
            if (texto != null && texto.Length > LargoMaximoComentario) texto = texto.Substring(0, LargoMaximoComentario);
            return oTaraD.Revisar(id, valor, texto, idUsuario);
        }

        private static bool KgValido(decimal kg) => kg >= 0m && kg <= MaximoKg;

        private static bool SegundosValidos(double segundos) => !double.IsNaN(segundos) && segundos >= 0 && segundos <= MaximoSegundosAtras;
    }
}
