// Textos legibles (para el admin) de los codigos internos de las advertencias del POS: motivo por el
// que salio un producto sin agregarse, origen de la cantidad y tipos de evento de una venta en curso.
// Un solo lugar para que Actividades, la campana y el detalle digan lo mismo.
namespace WebCore.Helpers
{
    public static class AdvertenciasTextos
    {
        public static string Motivo(string motivo)
        {
            switch (motivo)
            {
                case Entidades.ProductoSinAgregar.MotivoCodigoBorrado: return "se borró el código";
                case Entidades.ProductoSinAgregar.MotivoCodigoCambiado: return "se cambió por otro código";
                case Entidades.ProductoSinAgregar.MotivoCantidadCero: return "la cantidad volvió a 0";
                case Entidades.ProductoSinAgregar.MotivoFinalizar: return "se apretó Finalizar sin agregarlo";
                case Entidades.ProductoSinAgregar.MotivoCierrePestana: return "se cerró la pestaña";
                default: return motivo ?? "";
            }
        }

        public static string Origen(string origen)
        {
            return origen == Entidades.ProductoSinAgregar.OrigenBalanza ? "Balanza" : "Manual";
        }

        public static string Revision(string revision)
        {
            switch (revision)
            {
                case Entidades.ProductoSinAgregar.RevisionJustificada: return "Justificada";
                case Entidades.ProductoSinAgregar.RevisionSospechosa: return "Sospechosa";
                default: return "Sin revisar";
            }
        }

        // Nombre del tipo de evento de una venta en curso, para Actividades y la linea de tiempo.
        public static string TipoEvento(string tipo)
        {
            switch (tipo)
            {
                case Entidades.VentaBorradorEvento.TipoCierrePestana: return "Cierre de pestaña con venta en curso";
                case Entidades.VentaBorradorEvento.TipoLogout: return "Sesión cerrada con venta en curso";
                case Entidades.VentaBorradorEvento.TipoCierreCaja: return "Cierre de caja con venta en curso";
                case Entidades.VentaBorradorEvento.TipoRecuperada: return "Venta en curso recuperada";
                case Entidades.VentaBorradorEvento.TipoDescartada: return "Venta en curso descartada";
                default: return tipo ?? "";
            }
        }

        // Tipo de evento de la bitacora que guarda la PC con el POS sin conexion (Scripts/app/pos-offline-app.js, anotar).
        public static string EventoSinConexion(string tipo)
        {
            switch (tipo)
            {
                case "agregado": return "Agregó";
                case "quitado": return "Quitó";
                case "cierre": return "Cerró o recargó la pantalla.";
                case "salir": return "Tocó «Salir».";
                case "reabierta": return "Volvió a abrir la venta.";
                case "continuada": return "Eligió continuar la venta.";
                case "cancelada": return "Canceló la venta.";
                case "traspaso": return "Trajo la venta del POS normal.";
                default: return tipo ?? "";
            }
        }

        // Que paso en un episodio de tara de balanza (ver docs/DECISIONS.md "Taras de balanza"), para Actividades y el detalle.
        public static string TipoTaraBalanza(string tipo)
        {
            switch (tipo)
            {
                case Entidades.TaraBalanzaEpisodio.TipoTaraVentaAnterior: return "era el primer producto de la venta y la balanza estaba tarada";
                case Entidades.TaraBalanzaEpisodio.TipoTaraConsumida: return "la tara ya se había usado en el producto anterior";
                case Entidades.TaraBalanzaEpisodio.TipoTaraRepetida: return "se volvió a tarar con el mismo valor sin mover la bolsa";
                case Entidades.TaraBalanzaEpisodio.TipoTaraVencida: return "pasó demasiado tiempo desde que se taró";
                case Entidades.TaraBalanzaEpisodio.TipoCruceSinCero: return "se pesó con la tara puesta (el peso pasó de negativo a positivo sin parar en cero)";
                case Entidades.TaraBalanzaEpisodio.TipoVentaPreviaANegativo: return "productos pesados con la tara puesta antes de que apareciera el negativo";
                case Entidades.TaraBalanzaEpisodio.TipoTaraQuitadaEnNegativo: return "se quitó la tara cuando el negativo todavía no llegaba a la tara";
                default: return tipo ?? "";
            }
        }

        // Como termino el episodio de tara.
        public static string MotivoCierreTara(string motivo)
        {
            switch (motivo)
            {
                case Entidades.TaraBalanzaEpisodio.MotivoConfirmada: return "el cajero registró el producto igual";
                case Entidades.TaraBalanzaEpisodio.MotivoDescartada: return "el cajero volvió a tarar, movió la bolsa o cambió de producto";
                case Entidades.TaraBalanzaEpisodio.MotivoCero: return "la balanza volvió a cero";
                case Entidades.TaraBalanzaEpisodio.MotivoTaraBorrada: return "se borró la tara estando en negativo";
                case Entidades.TaraBalanzaEpisodio.MotivoCierrePestana: return "se cerró la pantalla con la tara puesta";
                case Entidades.TaraBalanzaEpisodio.MotivoSalida: return "se salió de la pantalla con la tara puesta";
                default: return motivo ?? "";
            }
        }

        // Como confirmo el cajero una advertencia de tara (2026-12-09).
        public static string ConfirmacionTara(string confirmacion)
        {
            switch (confirmacion)
            {
                case Entidades.TaraBalanzaEpisodio.ConfirmacionEspacio: return "con la barra espaciadora";
                case Entidades.TaraBalanzaEpisodio.ConfirmacionBoton: return "con el botón Registrar igual";
                default: return "";
            }
        }

        public static string PantallaTara(string pantalla)
        {
            return pantalla == Entidades.TaraBalanzaEpisodio.PantallaExpendio ? "Expendios" : "Ventas";
        }

        // Nombre del tipo de evento de un borrador de Compras/Stock/Movimientos/Embutidos, para la linea
        // de tiempo de su detalle. Mismos valores de string que TipoEvento (CIERRE_PESTANA/LOGOUT/
        // RECUPERADA/DESCARTADA, sin CIERRE_CAJA: estos modulos no tienen caja), texto distinto porque no
        // es "una venta".
        public static string TipoEventoGenerico(string tipo)
        {
            switch (tipo)
            {
                case Entidades.BorradorGenericoEvento.TipoCierrePestana: return "Cierre de pestaña con el formulario sin guardar";
                case Entidades.BorradorGenericoEvento.TipoLogout: return "Sesión cerrada con el formulario sin guardar";
                case Entidades.BorradorGenericoEvento.TipoRecuperada: return "Borrador recuperado";
                case Entidades.BorradorGenericoEvento.TipoDescartada: return "Borrador descartado";
                default: return tipo ?? "";
            }
        }
    }
}
