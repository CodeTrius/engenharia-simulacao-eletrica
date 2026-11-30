namespace Faisca.Eletrica.Tests;

/// <summary>Cenários do nível 1 do jogo: fonte → fio → chave → lâmpada.</summary>
public class Nivel1Tests
{
    [Fact]
    public void Manivela_acende_a_lampada_pela_chave()
    {
        var c = new Circuit();
        int gerador = c.AddNode("gerador +"), entradaChave = c.AddNode("chave"),
            lampadaEntrada = c.AddNode("lâmpada"), lampadaSaida = c.AddNode("retorno");
        var bitola = WireGauge.FromCrossSection(1.5);

        var manivela = c.Add(DcGenerator.FromRating("manivela", gerador, Circuit.Ground, 14, 120, 0.4));
        var fioIda = c.Add(new Wire("fio de ida", gerador, entradaChave, bitola, 5));
        var chave = c.Add(new Switch("chave", entradaChave, lampadaEntrada));
        var lampada = c.Add(new IncandescentLamp("lâmpada", lampadaEntrada, lampadaSaida, 12, 21));
        c.Add(new Wire("fio de volta", lampadaSaida, Circuit.Ground, bitola, 5));
        manivela.SpeedRpm = 120;

        c.Run(1, 0.01);

        Assert.True(lampada.RelativeLuminousFlux < 1e-6);
        Assert.Equal(0, manivela.Torque, 6);

        chave.IsClosed = true;
        c.Run(1, 0.01);

        Assert.InRange(lampada.RelativeLuminousFlux, 0.8, 1.6);
        Assert.InRange(manivela.Torque, 1.5, 3);
        Assert.False(fioIda.IsOverloaded);
        Assert.Empty(c.Events);
    }

    [Fact]
    public void Curto_na_manivela_com_fio_fino_queima_a_isolacao()
    {
        var c = new Circuit();
        int gerador = c.AddNode("gerador +");
        var manivela = c.Add(DcGenerator.FromRating("manivela", gerador, Circuit.Ground, 14, 120, 0.4));
        var fio = c.Add(new Wire("fio fino", gerador, Circuit.Ground, WireGauge.FromCrossSection(0.5), 1));
        manivela.SpeedRpm = 120;

        double torqueNoCurto = manivela.Torque;
        var eventos = c.Run(60, 0.01);

        Assert.True(torqueNoCurto > 30);
        Assert.Contains(eventos, e => e.Kind == SimulationEventKind.InsulationFailed && e.Source == fio);
    }
}
