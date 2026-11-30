namespace Faisca.Eletrica.Tests;

public class LampTests
{
    private static (Circuit Circuit, IncandescentLamp Lamp) LampadaEm(double tensao)
    {
        var c = new Circuit();
        int n1 = c.AddNode();
        c.Add(new IdealVoltageSource("V", n1, Circuit.Ground, tensao));
        var lampada = c.Add(new IncandescentLamp("lâmpada", n1, Circuit.Ground, 12, 21));
        return (c, lampada);
    }

    [Fact]
    public void Na_tensao_nominal_dissipa_a_potencia_nominal()
    {
        var (c, lampada) = LampadaEm(12);

        c.Run(1, 0.001);

        Assert.InRange(lampada.Power.Real, 21 * 0.99, 21 * 1.01);
        Assert.InRange(lampada.RelativeLuminousFlux, 0.99, 1.01);
    }

    [Fact]
    public void Lampada_fria_puxa_cerca_de_15_vezes_a_corrente_nominal()
    {
        var (_, lampada) = LampadaEm(12);

        double razao = lampada.Current.Real / (21.0 / 12);

        Assert.InRange(razao, 12, 17);
    }

    [Fact]
    public void Subtensao_segue_as_leis_empiricas_das_incandescentes()
    {
        // Potência ∝ V^1,6 e fluxo luminoso ∝ V^3,4.
        var (c, lampada) = LampadaEm(0.9 * 12);

        c.Run(1, 0.001);

        double potencia = lampada.Power.Real / 21;
        Assert.InRange(potencia, Math.Pow(0.9, 1.6) * 0.98, Math.Pow(0.9, 1.6) * 1.02);
        Assert.InRange(lampada.RelativeLuminousFlux, Math.Pow(0.9, 3.4) * 0.985, Math.Pow(0.9, 3.4) * 1.015);
    }

    [Fact]
    public void Na_tensao_nominal_consome_a_vida_no_ritmo_nominal()
    {
        var (c, lampada) = LampadaEm(12);

        c.Run(3600, 1);

        Assert.InRange(lampada.Wear, 0.001 * 0.99, 0.001 * 1.01);
        Assert.False(lampada.BurnedOut);
    }

    [Fact]
    public void O_dobro_da_tensao_queima_a_lampada_em_minutos()
    {
        // Vida ∝ V^−13: 1000 h / 2^13 ≈ 7 min.
        var (c, lampada) = LampadaEm(24);

        var eventos = c.Run(900, 0.05);

        var queima = Assert.Single(eventos);
        Assert.Equal(SimulationEventKind.FilamentBurnedOut, queima.Kind);
        Assert.InRange(queima.Time, 400, 480);
    }

    [Fact]
    public void Sobretensao_alta_funde_o_filamento_na_hora()
    {
        var (c, lampada) = LampadaEm(36);

        var eventos = c.Run(0.5, 0.001);

        var queima = Assert.Single(eventos);
        Assert.Equal(SimulationEventKind.FilamentBurnedOut, queima.Kind);
        Assert.True(queima.Time < 0.1);
        Assert.True(lampada.BurnedOut);
        Assert.Equal(0, lampada.Current.Magnitude, 9);
    }
}
