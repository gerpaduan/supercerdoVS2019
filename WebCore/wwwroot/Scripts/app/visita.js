// Medicion de la pagina de presentacion y de la pagina del comprobante (docs/DECISIONS.md "Visitas y publicidad"). Avisa al servidor que
// un navegador de verdad la abrio (robots y vistas previas no llegan aca) y si se toco el boton de WhatsApp. Si falla, no pasa nada.
// Uso: <script src="visita.js" data-aviso="/visita/entro" data-aviso-whatsapp="/visita/escribio">
(function () {
    "use strict";

    var datos = document.currentScript.dataset;

    function avisar(url, campos) {
        // keepalive: el aviso llega aunque la persona se vaya enseguida.
        fetch(url, { method: "POST", body: new URLSearchParams(campos || {}), keepalive: true, credentials: "same-origin" })
            .catch(function () { /* sin conexion o bloqueado: esa visita no se cuenta */ });
    }

    function entro() {
        avisar(datos.aviso, { o: new URLSearchParams(location.search).get("o") || "", r: document.referrer });
    }

    // Una pestana precargada o abierta de fondo cuenta recien cuando se la mira.
    if (document.visibilityState === "visible") {
        entro();
    } else {
        document.addEventListener("visibilitychange", function alMirar() {
            if (document.visibilityState !== "visible") return;
            document.removeEventListener("visibilitychange", alMirar);
            entro();
        });
    }

    if (datos.avisoWhatsapp) {
        document.addEventListener("click", function (evento) {
            if (evento.target.closest('a[href^="https://wa.me/"]')) avisar(datos.avisoWhatsapp);
        });
    }
})();
