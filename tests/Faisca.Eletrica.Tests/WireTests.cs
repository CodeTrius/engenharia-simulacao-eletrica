namespace Faisca.Eletrica.Tests;

public class WireTests
{
    private static (Circuit Circuit, Wire Wire) FioComCorrente(double secao, double corrente, double ambiente = 30)
    {
        var c = new Circuit { AmbientTemperature = ambiente };
        int n1 = c.AddNode();
        c.Add(new CurrentSource("I", n1, Circuit.Ground, corrente));
        var fio = c.Add(new Wire("fio", n1, Circuit.Ground, WireGauge.FromCrossSection(secao), 1));
        return (c, fio);
    }

    [Fact]
    public void Resistencia_a_20C_segue_a_IEC_60228()
    {
        var c = new Circuit { AmbientTemperature = 20 };
        var fio = c.Add(new Wire("fio", c.AddNode(), Circuit.Ground, WireGauge.FromCrossSection(2.5), 100));

        Assert.Equal(0.798, fio.Resistance, 9);
    }

    [Fact]
    public void Resistencia_sobe_com_a_temperatura()
    {
        var c = new Circuit();
        var fio = c.Add(new Wire("fio", c.AddNode(), Circuit.Ground, WireGauge.FromCrossSection(2.5), 100));

        fio.Temperature = 70;

        Assert.Equal(0.798 * (1 + 0.00393 * 50), fio.Resistance, 9);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(2.5)]
    [InlineData(10)]
    public void Na_capacidade_de_conducao_o_fio_estabiliza_em_70C(double secao)
    {
        var (c, fio) = FioComCorrente(secao, WireGauge.FromCrossSection(secao).Ampacity);

        var eventos = c.Run(1800, 1);

        Assert.InRange(fio.Temperature, 69.9, 70.1);
        Assert.Empty(eventos);
    }

    [Fact]
    public void Ambiente_de_40C_reduz_a_capacidade_como_a_tabela_40_da_NBR_5410()
    {
        // Fator de correção para PVC a 40 °C: 0,87.
        var (c, fio) = FioComCorrente(2.5, 0.87 * 24, ambiente: 40);

        c.Run(1800, 1);

        Assert.InRange(fio.Temperature, 69, 71);
    }

    [Fact]
    public void Temperatura_nao_depende_do_comprimento()
    {
        var c = new Circuit();
        int n1 = c.AddNode(), n2 = c.AddNode();
        var bitola = WireGauge.FromCrossSection(2.5);
        c.Add(new CurrentSource("I", n1, Circuit.Ground, 20));
        var curto = c.Add(new Wire("1 m", n1, n2, bitola, 1));
        var longo = c.Add(new Wire("50 m", n2, Circuit.Ground, bitola, 50));

        c.Run(600, 1);

        Assert.Equal(curto.Temperature, longo.Temperature, 9);
        Assert.True(curto.Temperature > 50);
    }

    [Fact]
    public void Curto_adiabatico_reproduz_o_fator_k_da_NBR_5410()
    {
        // I²t = k²S², com k = 115 para cobre com PVC, de 70 °C a 160 °C.
        const double corrente = 500;
        var (c, fio) = FioComCorrente(2.5, corrente);
        fio.Temperature = 70;

        var eventos = c.Run(0.5, 0.01);

        var falha = Assert.Single(eventos, e => e.Kind == SimulationEventKind.InsulationFailed);
        double secaoMm2 = fio.Gauge.EffectiveCopperArea * 1e6;
        double esperado = 115 * 115 * secaoMm2 * secaoMm2 / (corrente * corrente);
        Assert.InRange(falha.Time, esperado * 0.98, esperado * 1.02);
    }

    [Fact]
    public void Curto_franco_queima_a_isolacao_funde_o_fio_e_abre_o_circuito()
    {
        // Bateria de 12 V com 10 mΩ internos em curto por 1 m de fio de 0,5 mm².
        var c = new Circuit();
        int n1 = c.AddNode(), n2 = c.AddNode();
        c.Add(new IdealVoltageSource("bateria", n1, Circuit.Ground, 12));
        c.Add(new Resistor("resistência interna", n1, n2, 0.01));
        var fio = c.Add(new Wire("fio", n2, Circuit.Ground, WireGauge.FromCrossSection(0.5), 1));

        var eventos = c.Run(10, 0.001);

        Assert.Collection(eventos,
            e => Assert.Equal(SimulationEventKind.InsulationFailed, e.Kind),
            e => Assert.Equal(SimulationEventKind.ConductorMelted, e.Kind));
        Assert.True(fio.IsMelted);
        Assert.Equal(0, fio.Current.Magnitude, 9);
    }
}
