// Tests de la regla "Carga no se abre para un ingreso rapido de formula secreta sin elevacion" (docs/DECISIONS.md, 2026-12-02).
// Contexto: Carga lista como lineas manuales todos los ingredientes de un ingreso rapido que no sean "Auto", lo que delataria una formula
// secreta; en ese caso se manda a Ingreso rapido. Se prueban las 8 combinaciones: solo una redirige.
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class FormulaSecretaCargaTests
    {
        // esIngresoRapido, formulaSecreta, tieneElevacion, redirige
        [Theory]
        [InlineData(true, true, false, true)]    // el unico caso que debe redirigir: ingreso rapido + secreta + sin elevacion
        [InlineData(true, true, true, false)]    // con elevacion vigente alguien con permiso ya vio la formula: se abre normal
        [InlineData(true, false, false, false)]  // ingreso rapido de formula comun: se abre normal
        [InlineData(true, false, true, false)]
        [InlineData(false, true, false, false)]  // elaborado comun con formula secreta: sus lineas manuales las cargo una persona y siguen visibles
        [InlineData(false, true, true, false)]
        [InlineData(false, false, false, false)]
        [InlineData(false, false, true, false)]
        public void CargaDebeRedirigirAIngresoRapido_SoloConIngresoRapidoSecretoSinElevacion(
            bool esIngresoRapido, bool formulaSecreta, bool tieneElevacion, bool esperado)
        {
            Assert.Equal(esperado, FormulaSecretaHelper.CargaDebeRedirigirAIngresoRapido(esIngresoRapido, formulaSecreta, tieneElevacion));
        }
    }
}
