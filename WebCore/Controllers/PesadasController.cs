// "Pesadas de la balanza" (solo administradores, 2026-12-26): lo que se peso y en que termino. Por defecto muestra lo que no
// termino en una venta; "Ver todas" agrega el resto. Solo lectura. Reglas en Negocio.PesadaBalanza; necesita Postgres y las tablas
// de la migracion 20261227. Ver docs/11-manual-de-uso/pantallas/Pesadas.Index.md y docs/DECISIONS.md "Historial de pesadas".
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using WebCore.Helpers;
using WebCore.Infrastructure;

namespace WebCore.Controllers
{
    public class PesadasController : Controller
    {
        // Mismo tope que Actividades.
        private const int MaxDiasRango = 7;
        private const int FilasMaximas = 500;

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly ILogger<PesadasController> _log;

        public PesadasController(WebCore.Services.IUsuarioSesionService sesion, ILogger<PesadasController> log)
        {
            _sesion = sesion;
            _log = log;
        }

        [HttpGet]
        public IActionResult Index(DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal = 0, int idVendedor = 0, string equipo = "", bool verTodas = false)
        {
            if (_sesion.UsuarioActual?.Admin != true)
                return View("~/Views/Shared/AccesoDenegado.cshtml");

            // Rango largo: se ajusta el desde, igual que en Actividades. Al revés no se toca: se avisa y no se consulta (RangoFechas.cs).
            DateTime hasta = (fechaHasta ?? DateTime.Today).Date;
            DateTime desde = (fechaDesde ?? hasta).Date;
            if ((hasta - desde).TotalDays >= MaxDiasRango) desde = hasta.AddDays(1 - MaxDiasRango);

            var model = new Models.PesadasViewModel
            {
                FechaDesde = desde,
                FechaHasta = hasta,
                DiasMaximos = MaxDiasRango,
                IdSucursal = idSucursal,
                IdVendedor = idVendedor,
                Equipo = equipo ?? "",
                VerTodas = verTodas,
                DiasRetencion = PesadasSettings.DiasRetencion
            };
            if (!PesadasSettings.Disponible(_sesion.Empresa))
            {
                model.Mensaje = "El historial de pesadas todavía no está disponible en este servidor.";
                return View(model);
            }

            try
            {
                var pesadasN = NegocioFactory.CrearPesadaBalanza(_sesion.Empresa);
                model.Sucursales = (NegocioFactory.CrearSucursal(_sesion.Empresa, _sesion.Parametros).findAll() ?? new List<Entidades.Sucursal>())
                    .Select(s => new KeyValuePair<int, string>(s.IdSucursal, s.SucursalNombre)).ToList();
                model.Vendedores = Vendedores();
                model.Equipos = pesadasN.ListarEquipos();
                if (RangoFechas.Invertido(desde, hasta))
                    model.Resultado.Avisos.Add(RangoFechas.Mensaje); // Mensaje reemplaza toda la pantalla: no se podría corregir la fecha
                else
                    model.Resultado = pesadasN.Consultar(new Entidades.PesadasFiltro
                    {
                        Desde = desde,
                        Hasta = hasta.AddDays(1),
                        IdSucursal = idSucursal,
                        IdOperador = idVendedor,
                        Equipo = model.Equipo
                    }, verTodas, FilasMaximas);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Pesadas de la balanza: no se pudo consultar (empresa {IdEmpresa}).", _sesion.Empresa.IdEmpresa);
                model.Mensaje = "No se pudieron leer las pesadas. Probá de nuevo; si sigue fallando, avisá a soporte.";
            }
            return View(model);
        }

        private List<KeyValuePair<int, string>> Vendedores()
        {
            var dt = NegocioFactory.CrearUsuario(_sesion.Empresa, _sesion.Parametros).obtenerUsuarios(true) ?? new DataTable();
            return dt.Rows.Cast<DataRow>()
                .Select(r => new KeyValuePair<int, string>(Convert.ToInt32(r["id"]), Convert.ToString(r["nombre"]) ?? ""))
                .OrderBy(v => v.Value).ToList();
        }
    }
}
