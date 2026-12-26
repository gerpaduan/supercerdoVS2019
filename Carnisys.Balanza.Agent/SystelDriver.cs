using System.IO.Ports;
using System.Text.RegularExpressions;

namespace Carnisys.Balanza.Agent
{
    internal sealed class SystelDriver : IBalanzaDriver
    {
        public string Marca => "Systel";

        public string Modelo => "SystelGenerica";

        public void PrepararPuerto(SerialPort port, BalanzaConfig config)
        {
            port.StopBits = StopBits.One;
        }

        public void SolicitarPeso(SerialPort port)
        {
            var buffer = new byte[] { 7, 7 };
            port.Write(buffer, 0, buffer.Length);
        }

        // La Systel responde en ~100 ms y aguanta un pedido cada ~110 ms (el CarniSys de escritorio de SL la lee cada 100 ms).
        public bool LecturaRapida => true;

        // La trama trae 'e' (estable) o 'i' (inestable).
        public bool InformaEstable => true;

        // Trama Systel: [-]PPPPPP (gramos) + estado (e = estable, i = inestable) + checksum (XOR de los caracteres anteriores).
        // Verificado en 5.102 tramas de tres capturas reales (SL 2026-12-08, notebook 2026-12-12).
        private static readonly Regex Trama = new Regex(@"(-?)(\d{6})([ei])(.)", RegexOptions.Compiled);
        private static readonly Regex CodigoBalanza = new Regex(@"^(E\d)(.)$", RegexOptions.Compiled);

        public LecturaPeso ParsearRespuesta(string raw, BalanzaConfig config)
        {
            string texto = PesoHelper.LimpiarRaw(raw);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return LecturaPeso.CrearError("Sin respuesta de la balanza.", config, raw);
            }

            // 2026-12-12: primero la trama completa con checksum valido (la ultima, si llegaron dos pegadas). Da el mismo peso y
            // estado que la lectura de abajo para toda trama completa, y descarta las cortadas: "00085" (trama a medias al salir
            // del silencio de la TARA) se leia como 0,850 estable.
            var completa = ParsearTramaCompleta(texto, config, raw);
            if (completa != null)
            {
                return completa;
            }

            // Codigo propio de la balanza ("E3" + checksum = "E3v"): lo manda a veces en lugar del peso estable al aplicar una TARA
            // apretada en movimiento (capturas 2026-12-12). No es un peso; se informa con su codigo para el diagnostico.
            // TODO(claude): significado de los codigos E de la Systel sin confirmar (falta el manual del equipo).
            var codigo = CodigoBalanza.Match(texto);
            if (codigo.Success && (codigo.Groups[1].Value[0] ^ codigo.Groups[1].Value[1]) == codigo.Groups[2].Value[0])
            {
                var error = LecturaPeso.CrearError("La balanza informa el código " + codigo.Groups[1].Value + ".", config, raw, true);
                error.Codigo = codigo.Groups[1].Value;
                return error;
            }

            // Sin letra de estado no hay forma de saber si el peso es estable: es una trama cortada.
            if (texto.IndexOf('e') < 0 && texto.IndexOf('i') < 0)
            {
                return LecturaPeso.CrearError("Lectura Systel incompleta.", config, raw, true);
            }

            if (texto.Length > 20)
            {
                return LecturaPeso.CrearError("Respuesta Systel inválida.", config, raw, true);
            }

            bool esNegativo = false;
            int contar = 0;
            char[] indices = new char[texto.Length + 1];

            foreach (char letra in texto)
            {
                if (letra == '-')
                {
                    indices[contar++] = letra;
                    esNegativo = true;
                }

                if (contar == 3 && !esNegativo)
                {
                    indices[contar++] = '.';
                }
                else if (contar == 4 && esNegativo)
                {
                    indices[contar++] = '.';
                }

                if (char.IsDigit(letra))
                {
                    indices[contar++] = letra;
                }
            }

            if (contar <= 0)
            {
                return LecturaPeso.CrearError("No se pudo interpretar la lectura Systel.", config, raw, true);
            }

            string pesoTexto = new string(indices, 0, contar);
            bool inestable = texto.Contains("i") && !texto.Contains("ei");

            if (pesoTexto.Length < 5)
            {
                return LecturaPeso.CrearError("Lectura Systel incompleta.", config, raw, true);
            }

            if (!PesoHelper.TryParsePesoTexto(pesoTexto, out decimal peso))
            {
                return LecturaPeso.CrearError("Peso Systel inválido.", config, raw, true);
            }

            return PesoHelper.CrearLecturaOk(config, raw, peso, inestable);
        }

        // Ultima trama completa del texto cuyo checksum cierra, o null. El peso se arma con el mismo texto que la lectura de
        // siempre ("000.855", "-000.050") para que el valor salga identico.
        private static LecturaPeso ParsearTramaCompleta(string texto, BalanzaConfig config, string raw)
        {
            LecturaPeso ultima = null;
            foreach (Match m in Trama.Matches(texto))
            {
                int fin = m.Index + m.Length - 1;
                int xor = 0;
                for (int i = m.Index; i < fin; i++)
                {
                    xor ^= texto[i];
                }

                if (xor != texto[fin])
                {
                    continue;
                }

                string digitos = m.Groups[2].Value;
                string pesoTexto = m.Groups[1].Value + digitos.Substring(0, 3) + "." + digitos.Substring(3);
                if (PesoHelper.TryParsePesoTexto(pesoTexto, out decimal peso))
                {
                    ultima = PesoHelper.CrearLecturaOk(config, raw, peso, m.Groups[3].Value == "i");
                }
            }

            return ultima;
        }
    }
}
