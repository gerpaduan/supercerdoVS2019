// Envio por WhatsApp con link de descarga (2026-12-27, ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga"). Lo
// comun a ventas, expendios, cuenta corriente y pagos: preparar la ventana, guardar el link cuando el usuario abre WhatsApp, y listar
// o anular los links. Cada controlador decide ANTES si la persona puede ver ese registro y arma el EnvioWhatsAppPedido. El mensaje
// lo manda la persona desde su WhatsApp: el sistema no envia nada. La pagina que abre el cliente: ComprobantePublicoController.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Utilidades;
using WebCore.Controllers;
using WebCore.Infrastructure;

namespace WebCore.Helpers
{
    // Lo que cambia de un registro a otro.
    public sealed class EnvioWhatsAppPedido
    {
        // Origen, IdOrigen, Documento, Comercio y lo que muestra la pagina publica. El resto lo completa EnvioWhatsApp.
        public Entidades.ComprobanteLink Link { get; init; }

        // Filtros que cambian el PDF sin ser parte del documento (cuenta corriente: fecha, titular, anulados). Van en el sello: si no
        // son los mismos al abrir WhatsApp, el mensaje hablaria de otro PDF.
        public string Filtros { get; init; } = "";

        // Ficha del cliente; null si no hay (consumidor final, nombre escrito a mano).
        public Entidades.Persona Persona { get; init; }

        // Nombre a mostrar en la ventana cuando no hay ficha.
        public string NombreSinFicha { get; init; } = "";

        // Total o detalle corto al lado del titulo de la ventana.
        public string Resumen { get; init; } = "";

        // Sigue a "Hola X, " y termina en punto: "te enviamos ... .". Puede traer mas renglones.
        public string Frase { get; init; }

        // Que PDF enviar, si hay mas de uno: (valor, texto).
        public IReadOnlyList<(string Valor, string Texto)> Opciones { get; init; } = Array.Empty<(string, string)>();

        // Solo ventas: avisa que lo que se envia no es una factura.
        public bool AvisarSinFactura { get; init; }

        public Func<byte[]> GenerarPdf { get; init; }
    }

    public sealed class EnvioWhatsApp
    {
        private const int MaxTelefonoEscrito = 100;   // el mismo tope que la ficha de la persona
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

        private readonly Controller _controlador;
        private readonly IEmpresaContext _empresa;

        public EnvioWhatsApp(Controller controlador, IEmpresaContext empresa)
        {
            _controlador = controlador;
            _empresa = empresa;
        }

        public bool Disponible => ComprobanteLinkSettings.Disponible(_empresa);

        public IActionResult NoDisponible() => Error("El envío por WhatsApp no está disponible en este servidor.");

        public IActionResult Error(string mensaje) => _controlador.Json(new { ok = false, msg = mensaje });

        public static string Pesos(decimal importe) => "$ " + importe.ToString("N2", Cultura);

        // Pasa por double: Convert.ToDecimal(float) corta en 7 cifras y pierde los centavos de un importe grande.
        public static decimal AImporte(float importe) => Math.Round(Convert.ToDecimal((double)importe), 2);

        // Datos de la ventana "Enviar por WhatsApp". No guarda nada.
        public IActionResult Datos(EnvioWhatsAppPedido pedido)
        {
            string codigo = Negocio.ComprobanteLink.CrearCodigo();
            string link = UrlPublica(codigo, out bool soloRedLocal);
            string cliente = pedido.Persona != null ? (pedido.Persona.razonSocial ?? "").Trim() : "";
            string telefonoFicha = pedido.Persona != null ? (pedido.Persona.Telefono ?? "").Trim() : "";
            string vence = DateTime.Today.AddDays(ComprobanteLinkSettings.DiasVigencia).ToString("dd/MM/yyyy");

            return _controlador.Json(new
            {
                ok = true,
                documento = pedido.Link.Documento,
                opciones = pedido.Opciones.Select(o => new { valor = o.Valor, texto = o.Texto }),
                avisarSinFactura = pedido.AvisarSinFactura,
                comprobante = pedido.Link.Comprobante,
                resumen = pedido.Resumen,
                cliente,
                clienteVisible = cliente != "" ? cliente : pedido.NombreSinFicha,
                telefono = telefonoFicha,
                telefonoWhatsApp = Negocio.TelefonoWhatsApp.Normalizar(telefonoFicha),
                // A una persona global (no es de esta empresa) no se le guarda el numero.
                puedeGuardarTelefono = pedido.Persona != null && pedido.Persona.IdEmpresa == _empresa.IdEmpresa,
                link,
                soloRedLocal,
                sello = SelloComprobanteLink.Crear(Proteccion(), _empresa.IdEmpresa, pedido.Link.Origen, pedido.Link.IdOrigen, DocumentoSellado(pedido), codigo),
                mensaje = "Hola" + (cliente == "" ? "" : " " + cliente) + ", " + pedido.Frase +
                          "\n\nDescargá el PDF desde acá:\n" + link + "\n\nEl link vence el " + vence + "."
            });
        }

        // El usuario toco "Abrir WhatsApp": guarda el link con una copia del PDF y devuelve el numero como lo pide WhatsApp.
        public IActionResult Crear(EnvioWhatsAppPedido pedido, string sello, string telefono, bool guardarTelefono, Entidades.Usuario quien)
        {
            telefono = (telefono ?? "").Trim();
            string numero = Negocio.TelefonoWhatsApp.Normalizar(telefono);
            if (numero == "" || telefono.Length > MaxTelefonoEscrito)
                return Error("Revisá el número: tiene que llevar el código de área. Ejemplo: 341 555-0134.");

            var link = pedido.Link;
            string codigo = SelloComprobanteLink.Leer(Proteccion(), sello, _empresa.IdEmpresa, link.Origen, link.IdOrigen, DocumentoSellado(pedido));
            if (codigo == "") return Error("La ventana estuvo abierta mucho tiempo. Cerrala y volvé a abrirla.");

            try
            {
                link.CodigoHash = Negocio.ComprobanteLink.Hash(codigo);
                link.Pdf = pedido.GenerarPdf();
                link.Telefono = numero;
                link.IdUsuario = quien.Id;
                link.NombreUsuario = quien.Nombre;

                var repo = NegocioFactory.CrearComprobanteLinkRepository(_empresa);
                if (repo.Guardar(link, ComprobanteLinkSettings.DiasVigencia) == null)
                    return Error("Este link se anuló. Cerrá la ventana y volvé a abrirla para generar otro.");

                // El numero en la ficha es un agregado: si no se puede, el envio sigue y se avisa.
                bool telefonoGuardado = guardarTelefono && pedido.Persona != null
                    && repo.GuardarTelefonoPersona(pedido.Persona.IdPersona, telefono);

                return _controlador.Json(new { ok = true, numero, telefonoGuardado });
            }
            catch (Exception ex)
            {
                Servicio<ILogger<EnvioWhatsApp>>().LogError(ex, "Envío por WhatsApp: no se pudo generar el link ({Origen} {IdOrigen}).", link.Origen, link.IdOrigen);
                return Error("No se pudo generar el link. Probá de nuevo.");
            }
        }

        public IActionResult Listar(string origen, int idOrigen)
        {
            var links = NegocioFactory.CrearComprobanteLinkRepository(_empresa).Listar(origen, idOrigen).Select(l => new
            {
                id = l.Id,
                comprobante = l.Comprobante,
                telefono = l.Telefono,
                creado = l.Creado.ToString("dd/MM/yyyy HH:mm"),
                usuario = l.NombreUsuario,
                vence = l.Vence.ToString("dd/MM/yyyy"),
                estado = l.Estado,
                descargas = l.Descargas
            });
            return _controlador.Json(new { ok = true, links });
        }

        public IActionResult Anular(string origen, int idOrigen, int idLink, Entidades.Usuario quien)
        {
            bool anulado = NegocioFactory.CrearComprobanteLinkRepository(_empresa).Anular(idLink, origen, idOrigen, quien.Id);
            return anulado ? _controlador.Json(new { ok = true }) : Error("Ese link ya estaba anulado.");
        }

        // La ficha se lee de nuevo: la que viene con la venta o el pago no siempre trae el telefono. null si es consumidor final.
        public static Entidades.Persona Ficha(Negocio.Persona personas, int? idPersona)
        {
            if (!idPersona.HasValue || idPersona.Value <= 0) return null;
            var persona = personas.findById(idPersona.Value);
            return persona == null || persona.IdPersona <= 0 || personas.esConsumidorFinal(persona) ? null : persona;
        }

        private static string DocumentoSellado(EnvioWhatsAppPedido pedido) => pedido.Link.Documento + pedido.Filtros;

        // Direccion completa del link: la publica configurada o, si no hay, la que se esta usando.
        private string UrlPublica(string codigo, out bool soloRedLocal)
        {
            var pedido = _controlador.Request;
            string configurada = ComprobanteLinkSettings.UrlPublica;
            string raiz = configurada != "" ? configurada : pedido.Scheme + "://" + pedido.Host + pedido.PathBase;
            string url = raiz + ComprobantePublicoController.Ruta + codigo;
            soloRedLocal = !Uri.TryCreate(url, UriKind.Absolute, out var direccion) || ComprobanteLinkSettings.EsDireccionLocal(direccion.Host);
            return url;
        }

        private IDataProtectionProvider Proteccion() => Servicio<IDataProtectionProvider>();

        private T Servicio<T>() => _controlador.HttpContext.RequestServices.GetRequiredService<T>();
    }
}
