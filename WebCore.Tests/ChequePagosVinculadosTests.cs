using Entidades;
using WebCore.Controllers;
using Xunit;

namespace WebCore.Tests;

// Modificar un cheque no puede desvincularlo de sus pagos (incidencias-frecuentes.md, 2026-12-25).
public class ChequePagosVinculadosTests
{
    // Los valores de la base ganan siempre: la pantalla puede no mandarlos (0) o mandar los de un listado viejo.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 6)]
    public void Al_modificar_quedan_los_vinculos_de_la_base(int recibidoDePantalla, int entregadoAPantalla)
    {
        var cheque = new Cheque { Id = 1, RecibidoDe = recibidoDePantalla, EntregadoA = entregadoAPantalla };

        FinanzasController.ConservarPagosVinculados(cheque, new Cheque { Id = 1, RecibidoDe = 77, EntregadoA = 88 });

        Assert.Equal(77, cheque.RecibidoDe);
        Assert.Equal(88, cheque.EntregadoA);
    }

    [Fact]
    public void En_un_alta_no_cambia_nada()
    {
        var cheque = new Cheque { Id = 0 };

        FinanzasController.ConservarPagosVinculados(cheque, null!);

        Assert.Equal(0, cheque.RecibidoDe);
        Assert.Equal(0, cheque.EntregadoA);
    }
}
