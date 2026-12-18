// Limita los intentos fallidos de la contraseña al confirmar "Eliminar empresa" (2026-12-18, ver
// docs/03-modulos/administracion-sistema.md "Borrado de empresas"). Copia del patron de
// FormulaStepUpRateLimiter (clave por sesion) con contador propio: no se mezclan los intentos de dos
// flujos de autorizacion distintos. Config keys propias: Security:BorradoEmpresaStepUp*.
using System.Collections.Concurrent;
using System.Globalization;

namespace WebCore.Helpers
{
    public static class BorradoEmpresaStepUpRateLimiter
    {
        private sealed class AttemptState
        {
            public int Failures { get; set; }
            public DateTimeOffset FirstFailureUtc { get; set; }
            public DateTimeOffset? LockedUntilUtc { get; set; }
        }

        private static readonly ConcurrentDictionary<string, AttemptState> Attempts =
            new ConcurrentDictionary<string, AttemptState>(StringComparer.Ordinal);

        private static readonly object Sync = new object();

        // true (y cuanto falta) si la sesion esta bloqueada por demasiados intentos fallidos.
        public static bool IsBlocked(string sessionId, out TimeSpan retryAfter)
        {
            retryAfter = TimeSpan.Zero;
            CleanupExpiredEntries();

            if (!Attempts.TryGetValue(Key(sessionId), out var state) || !state.LockedUntilUtc.HasValue)
                return false;

            var remaining = state.LockedUntilUtc.Value - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
                return false;

            retryAfter = remaining;
            return true;
        }

        // Registra un intento fallido y devuelve cuantos quedan (para avisar "Te quedan N intentos") o si este
        // fallo dejo la sesion bloqueada.
        public static StepUpFailureResult RegisterFailure(string sessionId)
        {
            var now = DateTimeOffset.UtcNow;
            var window = GetWindow();
            var maxAttempts = GetMaxAttempts();
            var lockout = GetLockout();
            var key = Key(sessionId);

            lock (Sync)
            {
                var state = Attempts.GetOrAdd(key, _ => new AttemptState { Failures = 0, FirstFailureUtc = now });

                // Un bloqueo ya vencido, o una ventana de conteo vencida, reinician el contador.
                if (state.LockedUntilUtc.HasValue && state.LockedUntilUtc.Value <= now)
                {
                    state.Failures = 0;
                    state.FirstFailureUtc = now;
                    state.LockedUntilUtc = null;
                }

                if ((now - state.FirstFailureUtc) > window)
                {
                    state.Failures = 0;
                    state.FirstFailureUtc = now;
                    state.LockedUntilUtc = null;
                }

                state.Failures++;
                bool seBloqueo = state.Failures >= maxAttempts;
                if (seBloqueo)
                    state.LockedUntilUtc = now.Add(lockout);

                return new StepUpFailureResult(state.Failures, maxAttempts, lockout, seBloqueo);
            }
        }

        public static void Reset(string sessionId)
        {
            Attempts.TryRemove(Key(sessionId), out _);
        }

        private static string Key(string sessionId)
        {
            return "session:" + (sessionId ?? "unknown");
        }

        private static void CleanupExpiredEntries()
        {
            var now = DateTimeOffset.UtcNow;
            var maxAge = GetLockout() > GetWindow() ? GetLockout() : GetWindow();

            foreach (var pair in Attempts.ToArray())
            {
                var state = pair.Value;
                if (state == null)
                    continue;

                var inactive = now - state.FirstFailureUtc;
                var expiredLock = !state.LockedUntilUtc.HasValue || state.LockedUntilUtc.Value <= now;
                if (expiredLock && inactive > maxAge)
                    Attempts.TryRemove(pair.Key, out _);
            }
        }

        private static int GetMaxAttempts()
        {
            // Mismos valores por defecto que el resto de los step-up (5 intentos, ventana y bloqueo de 5 minutos).
            return GetInt("Security:BorradoEmpresaStepUpMaxAttempts", 5, 1, 10);
        }

        private static TimeSpan GetWindow()
        {
            return TimeSpan.FromMinutes(GetInt("Security:BorradoEmpresaStepUpWindowMinutes", 5, 1, 120));
        }

        private static TimeSpan GetLockout()
        {
            return TimeSpan.FromMinutes(GetInt("Security:BorradoEmpresaStepUpLockoutMinutes", 5, 1, 240));
        }

        private static int GetInt(string key, int fallback, int min, int max)
        {
            if (!int.TryParse(System.Configuration.ConfigurationManager.AppSettings[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                return fallback;

            return Math.Min(Math.Max(value, min), max);
        }
    }
}
