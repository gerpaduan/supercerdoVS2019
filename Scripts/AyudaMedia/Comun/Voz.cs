// Voz de los tutoriales: convierte cada texto del guion en un .wav con un motor TTS local. Hoy Piper
// (OSS, gratis, sin servicios externos; decision 2026-11-09 en docs/DECISIONS.md). Detras de una interfaz para poder
// cambiar de motor sin tocar los escenarios.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AyudaMedia.Comun;

public interface ISintetizadorVoz
{
    // Genera el .wav del texto en rutaWav y devuelve su duracion.
    Task<TimeSpan> SintetizarAsync(string texto, string rutaWav);
}

public sealed class PiperSintetizador : ISintetizadorVoz
{
    // Silencio entre frases dentro de un mismo texto, en segundos. Piper usa 0,2 por defecto, que al leer una lista
    // de pasos ("Codigo, y Enter. La cantidad, y Enter.") suena corrido. El usuario comparo muestras de 0,35 y
    // 0,6 el 2026-12-29 (eligio 0,35) y el 2026-12-30 volvio a elegir 0,6: fue la mejor de todas.
    private const double PausaEntreFrasesSegundos = 0.6;

    private readonly string _exe;
    private readonly string _modelo;
    private readonly double _velocidad;

    // AYUDA_MEDIA_PIPER: ruta a piper.exe. AYUDA_MEDIA_VOZ: ruta al modelo .onnx (con su .onnx.json al lado).
    // velocidad: 1 = normal, 1.1 = 10% mas rapido. Piper la aplica al generar (--length_scale = 1/velocidad), asi
    // la voz suena natural, sin estirar el audio despues.
    public static PiperSintetizador DesdeEntorno(double velocidad = 1.0)
    {
        if (velocidad < 0.5 || velocidad > 2.0)
            throw new ArgumentOutOfRangeException(nameof(velocidad), "Velocidad de voz fuera de rango (0.5 a 2).");
        static string Requerida(string nombre) =>
            Environment.GetEnvironmentVariable(nombre)
            ?? throw new InvalidOperationException($"Falta la variable de entorno {nombre} (ver docs/11-manual-de-uso/README.md).");

        string exe = Requerida("AYUDA_MEDIA_PIPER");
        string modelo = Requerida("AYUDA_MEDIA_VOZ");
        if (!File.Exists(exe)) throw new FileNotFoundException("No existe piper.exe", exe);
        if (!File.Exists(modelo)) throw new FileNotFoundException("No existe el modelo de voz", modelo);
        return new PiperSintetizador(exe, modelo, velocidad);
    }

    private PiperSintetizador(string exe, string modelo, double velocidad)
    {
        _exe = exe;
        _modelo = modelo;
        _velocidad = velocidad;
    }

    // Palabras que daniela dice poco claras, corregidas de a una con el usuario (2026-12-30, ver docs/DECISIONS.md
    // 2026-12-08 (c)). Piper lee mal la ultima silaba ("compra" sonaba "coma"; "importe", "impote"). En lugar de la
    // palabra se le pasan los sonidos de espeak con esa silaba separada. PausaSiSigue agrega la pausa corta (coma) cuando
    // despues viene otra palabra. Se aplican en orden: lo especifico va antes que lo general.
    // Agregar aca SOLO palabras que el usuario haya escuchado y aprobado.
    private static readonly (string Palabra, string Original, string Corregido, bool PausaSiSigue)[] Pronunciaciones =
    {
        // kˈompɾa -> kˈom pɾˌaː
        ("compra", "k\u02C8omp\u027Ea", "k\u02C8om p\u027E\u02CCa\u02D0", true),
        // "importe sale": impˈoɾte sˈale -> impˈoɾ tˌeː, sˈale (vocal larga y pausa: asi se aprobo en esa frase)
        ("importe", "imp\u02C8o\u027Ete s\u02C8ale", "imp\u02C8o\u027E t\u02CCe\u02D0, s\u02C8ale", false),
        // En el resto, impˈoɾte -> impˈoɾ te: con la vocal larga al final de la frase sonaba "importer".
        ("importe", "imp\u02C8o\u027Ete", "imp\u02C8o\u027E te", false),
    };

    // En las frases corregidas se baja el azar de Piper (por defecto 0,667 y 0,8): no repite igual el mismo texto y con
    // menos azar la silaba corregida sale siempre marcada. Son los valores de la muestra aprobada.
    private const double RuidoFraseCorregida = 0.333;
    private const double RuidoDuracionFraseCorregida = 0.3;

    public async Task<TimeSpan> SintetizarAsync(string texto, string rutaWav)
    {
        double escala = 1.0 / _velocidad;
        if (ContarPalabrasACorregir(texto) == 0)
        {
            await EjecutarPiperAsync(texto, rutaWav, escala);
            return DuracionWav(rutaWav);
        }

        // 1) Una pasada normal con --debug solo para saber que sonidos usa Piper en cada frase (ese audio se descarta).
        // 2) Cada frase se genera entera a partir de los sonidos, corregidos si hace falta. No se corta ninguna palabra:
        //    se une en las pausas entre frases, que es lo que Piper hace por dentro.
        string temporal = rutaWav + ".frase.wav";
        string configSonidos = rutaWav + ".sonidos.json";
        using var acumulado = new MemoryStream();
        int frecuencia = 0;
        try
        {
            string registro = await EjecutarPiperAsync(texto, temporal, escala, "--debug");
            var frases = SonidosPorFrase(registro);
            EscribirConfigDeSonidos(configSonidos);

            int corregidas = 0;
            foreach (string sonidos in frases)
            {
                string corregido = CorregirSonidos(sonidos, out int cambios);
                corregidas += cambios;
                string[] opciones = cambios == 0
                    ? new[] { "--config", configSonidos }
                    : new[] { "--config", configSonidos, "--noise_scale", Numero(RuidoFraseCorregida), "--noise_w", Numero(RuidoDuracionFraseCorregida) };
                await EjecutarPiperAsync(corregido, temporal, escala, opciones);
                (frecuencia, byte[] muestras) = LeerPcm16Mono(temporal);
                acumulado.Write(muestras); // incluye la pausa que Piper agrega al final de cada frase
            }

            // Si espeak devolviera otros sonidos para la palabra, la correccion no se aplicaria sin que nadie lo note.
            int esperadas = ContarPalabrasACorregir(texto);
            if (corregidas != esperadas)
                throw new InvalidOperationException($"Pronunciacion: se esperaban {esperadas} correcciones y se aplicaron {corregidas} en '{texto}'. Sonidos: {string.Join(" | ", frases)}");
        }
        finally
        {
            if (File.Exists(temporal)) File.Delete(temporal);
            if (File.Exists(configSonidos)) File.Delete(configSonidos);
        }

        EscribirWavPcm16Mono(rutaWav, frecuencia, acumulado.ToArray());
        return DuracionWav(rutaWav);
    }

    private static int ContarPalabrasACorregir(string texto) =>
        Pronunciaciones.Select(p => p.Palabra).Distinct().Sum(palabra => Regex.Matches(texto, $@"\b{palabra}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Count);

    // Reemplaza las palabras completas de la lista; con PausaSiSigue agrega la coma si despues viene otra palabra.
    private static string CorregirSonidos(string sonidos, out int cambios)
    {
        int total = 0;
        foreach (var (_, original, corregido, pausaSiSigue) in Pronunciaciones)
        {
            sonidos = Regex.Replace(sonidos, $@"(?<!\S){Regex.Escape(original)}(?=(\s)|[.,;:!?]|$)", m =>
            {
                total++;
                return pausaSiSigue && m.Groups[1].Success ? corregido + "," : corregido;
            });
        }
        cambios = total;
        return sonidos;
    }

    // Saca del registro de Piper (--debug) los sonidos de cada frase, en orden.
    private static List<string> SonidosPorFrase(string registro)
    {
        var frases = Regex.Matches(registro, @"Converting \d+ phoneme\(s\) to ids: ([^\r\n]+)")
            .Select(m => m.Groups[1].Value.Trim()).ToList();
        if (frases.Count == 0)
            throw new InvalidOperationException("Piper no informo los sonidos del texto (--debug): cambio el formato del registro?");
        return frases;
    }

    // Copia de la configuracion de la voz con phoneme_type "text": Piper toma la entrada como sonidos y no como letras.
    private void EscribirConfigDeSonidos(string ruta)
    {
        var config = JsonNode.Parse(File.ReadAllText(_modelo + ".json"))
            ?? throw new InvalidOperationException($"Configuracion de voz vacia: {_modelo}.json");
        config["phoneme_type"] = "text";
        File.WriteAllText(ruta, config.ToJsonString(), new UTF8Encoding(false));
    }

    private static string Numero(double valor) => valor.ToString("0.###", CultureInfo.InvariantCulture);

    // Un solo llamado a Piper: texto -> .wav, con la velocidad (length_scale) indicada y opciones extra. Devuelve su registro.
    private async Task<string> EjecutarPiperAsync(string texto, string rutaWav, double escalaLargo, params string[] opciones)
    {
        var psi = new ProcessStartInfo(_exe)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            // Piper lee el texto en UTF-8 (sin BOM: un BOM lo pronunciaria como un caracter mas) y registra en UTF-8.
            StandardInputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false)
        };
        psi.ArgumentList.Add("--model");
        psi.ArgumentList.Add(_modelo);
        psi.ArgumentList.Add("--output_file");
        psi.ArgumentList.Add(rutaWav);
        psi.ArgumentList.Add("--length_scale");
        psi.ArgumentList.Add(Numero(escalaLargo));
        psi.ArgumentList.Add("--sentence_silence");
        psi.ArgumentList.Add(Numero(PausaEntreFrasesSegundos));
        foreach (string opcion in opciones) psi.ArgumentList.Add(opcion);

        using var proceso = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar Piper.");
        await proceso.StandardInput.WriteAsync(texto);
        proceso.StandardInput.Close();
        string registro = await proceso.StandardError.ReadToEndAsync();
        await proceso.StandardOutput.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        if (proceso.ExitCode != 0 || !File.Exists(rutaWav))
            throw new InvalidOperationException($"Piper fallo (codigo {proceso.ExitCode}) con el texto '{texto}':\n{registro}");
        return registro;
    }

    // Lee un .wav PCM de 16 bits mono (lo que genera Piper): devuelve la frecuencia y los bytes del bloque "data".
    private static (int Frecuencia, byte[] Muestras) LeerPcm16Mono(string ruta)
    {
        byte[] bytes = File.ReadAllBytes(ruta);
        int frecuencia = 0;
        int i = 12; // salta "RIFF" + tamano + "WAVE"
        while (i + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, i, 4);
            int largo = BitConverter.ToInt32(bytes, i + 4);
            if (id == "fmt ")
            {
                short canales = BitConverter.ToInt16(bytes, i + 8 + 2);
                short bits = BitConverter.ToInt16(bytes, i + 8 + 14);
                if (canales != 1 || bits != 16)
                    throw new InvalidOperationException($"{ruta}: se esperaba PCM de 16 bits mono y es de {canales} canal(es) y {bits} bits.");
                frecuencia = BitConverter.ToInt32(bytes, i + 8 + 4);
            }
            else if (id == "data" && frecuencia > 0)
            {
                // Si el encabezado declara mas de lo que hay (streaming), se toma hasta el final del archivo.
                int disponible = Math.Min(largo < 0 ? int.MaxValue : largo, bytes.Length - (i + 8));
                return (frecuencia, bytes.AsSpan(i + 8, disponible).ToArray());
            }
            i += 8 + largo + (largo % 2);
        }
        throw new InvalidOperationException($"No se pudo leer el audio de {ruta}.");
    }

    // Escribe un .wav PCM de 16 bits mono con encabezado estandar de 44 bytes.
    private static void EscribirWavPcm16Mono(string ruta, int frecuencia, byte[] muestras)
    {
        using var salida = new BinaryWriter(File.Create(ruta));
        salida.Write(Encoding.ASCII.GetBytes("RIFF"));
        salida.Write(36 + muestras.Length);
        salida.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        salida.Write(16);                 // tamano del bloque fmt
        salida.Write((short)1);           // PCM
        salida.Write((short)1);           // mono
        salida.Write(frecuencia);
        salida.Write(frecuencia * 2);     // bytes por segundo
        salida.Write((short)2);           // bytes por muestra
        salida.Write((short)16);          // bits
        salida.Write(Encoding.ASCII.GetBytes("data"));
        salida.Write(muestras.Length);
        salida.Write(muestras);
    }

    // Duracion de un .wav PCM: tamano del bloque "data" / bytes por segundo del bloque "fmt ".
    internal static TimeSpan DuracionWav(string ruta)
    {
        byte[] bytes = File.ReadAllBytes(ruta);
        int bytesPorSegundo = 0;
        int i = 12; // salta "RIFF" + tamano + "WAVE"
        while (i + 8 <= bytes.Length)
        {
            string id = Encoding.ASCII.GetString(bytes, i, 4);
            int largo = BitConverter.ToInt32(bytes, i + 4);
            if (id == "fmt ")
                bytesPorSegundo = BitConverter.ToInt32(bytes, i + 8 + 8);
            else if (id == "data" && bytesPorSegundo > 0)
                return TimeSpan.FromSeconds((double)largo / bytesPorSegundo);
            i += 8 + largo + (largo % 2);
        }
        throw new InvalidOperationException($"No se pudo leer la duracion de {ruta}.");
    }
}
