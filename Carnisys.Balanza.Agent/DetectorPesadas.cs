// Los agentes (net472, C# 7.3) no conocen las anotaciones de nulabilidad; WebCore.Tests (net10) compila este archivo para probarlo.
#if NETCOREAPP
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;

namespace Carnisys.Balanza.Agent
{
    // Una pesada: desde que la balanza sale de cero hasta que vuelve a cero.
    internal sealed class PesadaDetectada
    {
        public Guid Id { get; set; }
        // Hora de la PC de la primera y la ultima lectura con peso.
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        // Pesos que quedaron quietos, en orden ("1,670 -> 1,115"). Vacia = todavia no es una pesada (no se guarda).
        public List<decimal> Tramos { get; } = new List<decimal>();
        // El peso ahora mismo esta quieto (y ya cuenta como tramo).
        public bool Quieta { get; set; }
        public bool Confirmada { get { return Tramos.Count > 0; } }
        public decimal Peso { get { return Tramos.Count > 0 ? Tramos.Max() : 0m; } }
    }

    // Lo que paso con una lectura. Puede traer las dos cosas: se cerro una pesada y empezo otra.
    internal sealed class CambioPesada
    {
        // La pesada en curso se confirmo o sumo un peso quieto nuevo.
        public PesadaDetectada Actualizada { get; set; }
        // Termino una pesada confirmada.
        public PesadaDetectada Terminada { get; set; }
    }

    // Reconoce las pesadas en la seguidilla de lecturas (2026-12-26, historial de pesadas). Logica pura: mira solo los kilos y el
    // tiempo, sin nada propio de una marca. Lo unico que cambia entre marcas es si informan que el peso esta estable: si lo informan
    // se descartan las lecturas inestables; si no, se pide que el peso quede igual un poco mas de tiempo.
    // Umbrales medidos con las capturas reales de la Systel (WebCore.Tests/js/fixtures): exigir 1 s perdia pesadas de verdad.
    internal sealed class DetectorPesadas
    {
        // Menos que esto es el plato vacio (restos, vibracion).
        public const decimal PesoMinimoKg = 0.020m;
        // Diferencia que se sigue considerando el mismo peso (una division de la balanza).
        public const decimal ToleranciaKg = 0.005m;
        public const int LecturasIgualesMinimas = 2;
        // Tiempo que el peso tiene que quedar quieto, segun la marca informe o no el peso estable.
        public const int QuietoConEstableMs = 280;
        public const int QuietoSinEstableMs = 500;
        // Dos lecturas mas separadas que esto no prueban que el peso estuvo quieto en el medio.
        public const int HuecoMaximoMs = 3000;
        // Sin lecturas validas este tiempo (cable desenchufado, balanza apagada) la pesada se da por terminada.
        public const int SinLecturaCierreMs = 60000;
        // Tope de pesos por pesada: si algo queda siempre sobre el plato la balanza nunca vuelve a cero. Se cierra y sigue en otra.
        public const int TramosMaximos = 40;

        private PesadaDetectada _actual;
        private long _ultimaValidaMs;
        // Peso que se esta mirando si queda quieto.
        private bool _hayMeseta;
        private bool _mesetaContada;
        private decimal _mesetaPeso;
        private long _mesetaDesdeMs;
        private int _mesetaLecturas;

        // Pesada en curso (confirmada o no), o null con el plato vacio.
        public PesadaDetectada Actual { get { return _actual; } }

        // valida: la lectura trae un peso (false: error, silencio o balanza desconectada).
        // estable: lo que dijo la balanza; se ignora si la marca no lo informa (informaEstable = false).
        // ms: reloj que nunca retrocede (no el de Windows). Devuelve null si no hay nada para guardar.
        public CambioPesada Procesar(bool valida, decimal peso, bool estable, bool informaEstable, long ms, DateTime hora)
        {
            var cambio = new CambioPesada();
            if (_actual != null && ms - _ultimaValidaMs > SinLecturaCierreMs)
            {
                Cerrar(cambio);
            }

            if (!valida)
            {
                return Resultado(cambio);
            }

            if (ms - _ultimaValidaMs > HuecoMaximoMs)
            {
                CortarMeseta();
            }
            _ultimaValidaMs = ms;
            bool cuenta = estable || !informaEstable;

            // Plato vacio: termina la pesada, salvo que la balanza diga que todavia se esta moviendo.
            if (peso < PesoMinimoKg)
            {
                CortarMeseta();
                if (_actual != null && cuenta)
                {
                    Cerrar(cambio);
                }
                return Resultado(cambio);
            }

            if (_actual == null)
            {
                _actual = new PesadaDetectada { Id = Guid.NewGuid(), Desde = hora };
            }
            _actual.Hasta = hora;

            if (!cuenta)
            {
                CortarMeseta();
                return Resultado(cambio);
            }

            if (!_hayMeseta || Math.Abs(peso - _mesetaPeso) > ToleranciaKg)
            {
                CortarMeseta();
                _hayMeseta = true;
                _mesetaPeso = peso;
                _mesetaDesdeMs = ms;
                _mesetaLecturas = 1;
                return Resultado(cambio);
            }

            _mesetaLecturas++;
            int quietoMs = informaEstable ? QuietoConEstableMs : QuietoSinEstableMs;
            if (_mesetaContada || _mesetaLecturas < LecturasIgualesMinimas || ms - _mesetaDesdeMs < quietoMs)
            {
                return Resultado(cambio);
            }

            // El peso quedo quieto: es un tramo nuevo, salvo que haya vuelto al mismo peso despues de moverse.
            _mesetaContada = true;
            _actual.Quieta = true;
            if (_actual.Tramos.Count == 0 || Math.Abs(_actual.Tramos[_actual.Tramos.Count - 1] - peso) > ToleranciaKg)
            {
                if (_actual.Tramos.Count >= TramosMaximos)
                {
                    Cerrar(cambio);
                    _actual = new PesadaDetectada { Id = Guid.NewGuid(), Desde = hora, Hasta = hora, Quieta = true };
                    _hayMeseta = true;
                    _mesetaContada = true;
                    _mesetaPeso = peso;
                    _mesetaDesdeMs = ms;
                }
                _actual.Tramos.Add(peso);
                cambio.Actualizada = _actual;
            }
            return Resultado(cambio);
        }

        private void Cerrar(CambioPesada cambio)
        {
            _actual.Quieta = false;
            if (_actual.Confirmada)
            {
                cambio.Terminada = _actual;
            }
            _actual = null;
            CortarMeseta();
        }

        private void CortarMeseta()
        {
            _hayMeseta = false;
            _mesetaContada = false;
            _mesetaLecturas = 0;
            if (_actual != null)
            {
                _actual.Quieta = false;
            }
        }

        private static CambioPesada Resultado(CambioPesada cambio)
        {
            return cambio.Actualizada != null || cambio.Terminada != null ? cambio : null;
        }
    }
}
