// Textos de ayuda de Cobros con tarjeta (Mercado Pago Point por titular, etapa 5, 2026-12-18): "que vamos a hacer", ayuda e
// imagen de cada paso del asistente y de cada pantalla, mas las preguntas frecuentes. Salen de
// WebCore/Recursos/Ayuda/mercadopago.es.json (embebido en el .dll), asi que se corrigen sin tocar vistas ni logica.
// Es independiente del manual general (Helpers/AyudaService, que lee los .md de docs/): aca van los textos CORTOS que se
// muestran dentro del flujo; el detalle de cada pantalla sigue en su .md de docs/11-manual-de-uso.
using System.Reflection;
using System.Text.Json;

namespace WebCore.Services.MercadoPago
{
    // Ayuda de un paso o de una pantalla (clave = "asistente-N", "cobros-tarjeta", "points", "cobros").
    public sealed class MpAyudaContexto
    {
        public string Titulo { get; init; } = "";
        public string QueVamosAHacer { get; init; } = "";
        public List<string> Ayuda { get; init; } = new();
        // Ruta dentro de wwwroot/ayuda/media/ ("" = sin imagen).
        public string Imagen { get; init; } = "";
        // Ids de las preguntas frecuentes que se muestran en este contexto.
        public List<string> Preguntas { get; init; } = new();
    }

    public sealed class MpAyudaPregunta
    {
        public string Id { get; init; } = "";
        public string Categoria { get; init; } = "";
        public string Pregunta { get; init; } = "";
        // Un parrafo por elemento. Texto plano: la vista lo codifica (nunca se interpreta como HTML).
        public List<string> Respuesta { get; init; } = new();
    }

    public interface IMpAyudaTextos
    {
        MpAyudaContexto? Contexto(string clave);
        // Preguntas de un contexto, en el orden del archivo; ids que no existen se ignoran.
        IReadOnlyList<MpAyudaPregunta> PreguntasDe(string clave);
        IReadOnlyList<MpAyudaPregunta> Preguntas { get; }
        IReadOnlyList<string> Claves { get; }
    }

    public sealed class MpAyudaTextos : IMpAyudaTextos
    {
        // Nombre logico del recurso embebido (ver WebCore.csproj).
        public const string RecursoJson = "ayuda-mp/mercadopago.es.json";

        private sealed class Archivo
        {
            public Dictionary<string, MpAyudaContexto> Contextos { get; init; } = new();
            public List<MpAyudaPregunta> Preguntas { get; init; } = new();
        }

        private static readonly JsonSerializerOptions Opciones = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        };

        private readonly Archivo _datos;

        // Con el recurso embebido (uso normal).
        public MpAyudaTextos() : this(LeerRecurso()) { }

        // Con un JSON dado (tests). Un JSON roto tira JsonException: un archivo de textos mal editado se tiene que
        // enterar en el primer arranque/test, no mostrar una ayuda vacia en silencio.
        public MpAyudaTextos(string json)
        {
            _datos = JsonSerializer.Deserialize<Archivo>(json, Opciones) ?? new Archivo();
        }

        public IReadOnlyList<MpAyudaPregunta> Preguntas => _datos.Preguntas;
        public IReadOnlyList<string> Claves => _datos.Contextos.Keys.ToList();

        public MpAyudaContexto? Contexto(string clave) =>
            clave != null && _datos.Contextos.TryGetValue(clave, out var c) ? c : null;

        public IReadOnlyList<MpAyudaPregunta> PreguntasDe(string clave)
        {
            var contexto = Contexto(clave);
            if (contexto == null) return Array.Empty<MpAyudaPregunta>();
            return contexto.Preguntas
                .Select(id => _datos.Preguntas.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal)))
                .Where(p => p != null)
                .Select(p => p!)
                .ToList();
        }

        // Reemplaza {titular} por el nombre del titular de la pantalla (sin nombre: "el titular").
        public static string Rellenar(string texto, string? titular) =>
            (texto ?? "").Replace("{titular}", string.IsNullOrWhiteSpace(titular) ? "el titular" : titular.Trim(), StringComparison.Ordinal);

        // Clave del contexto de un paso del asistente.
        public static string ClaveAsistente(int paso) => "asistente-" + paso;

        private static string LeerRecurso()
        {
            var assembly = typeof(MpAyudaTextos).Assembly;
            using var stream = assembly.GetManifestResourceStream(RecursoJson)
                ?? throw new InvalidOperationException("Falta el recurso embebido " + RecursoJson + " (ver WebCore.csproj).");
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }
}
