namespace Faisca.Eletrica.Tests;

public class SolverTests
{
    [Fact]
    public void Lei_de_Ohm_com_fonte_ideal()
    {
        var c = new Circuit();
        int n1 = c.AddNode();
        var fonte = c.Add(new IdealVoltageSource("V1", n1, Circuit.Ground, 12));
        var r = c.Add(new Resistor("R1", n1, Circuit.Ground, 6));

        Assert.Equal(2, r.Current.Real, 9);
        Assert.Equal(2, fonte.OutputCurrent.Real, 9);
        Assert.Equal(24, r.Power.Real, 9);
    }

    [Fact]
    public void Divisor_de_tensao()
    {
        var c = new Circuit();
        int n1 = c.AddNode(), n2 = c.AddNode();
        c.Add(new IdealVoltageSource("V1", n1, Circuit.Ground, 10));
        c.Add(new Resistor("R1", n1, n2, 1000));
        c.Add(new Resistor("R2", n2, Circuit.Ground, 3000));

        // O GMIN (1e-12 S por nó) desloca a tensão em nanovolts.
        Assert.Equal(7.5, c.Voltage(n2).Real, 6);
    }

    [Fact]
    public void Fonte_de_corrente_em_resistores_paralelos()
    {
        var c = new Circuit();
        int n1 = c.AddNode();
        c.Add(new CurrentSource("I1", n1, Circuit.Ground, 1));
        c.Add(new Resistor("R1", n1, Circuit.Ground, 2));
        c.Add(new Resistor("R2", n1, Circuit.Ground, 2));

        Assert.Equal(1, c.Voltage(n1).Real, 9);
    }

    [Fact]
    public void Trecho_flutuando_nao_quebra_a_solucao()
    {
        var c = new Circuit();
        int n1 = c.AddNode(), n2 = c.AddNode();
        var r = c.Add(new Resistor("solto", n1, n2, 10));

        c.Solve();

        Assert.Equal(0, r.Current.Magnitude, 12);
    }

    [Fact]
    public void Chave_aberta_nao_conduz_e_fechada_conduz()
    {
        var c = new Circuit();
        int n1 = c.AddNode(), n2 = c.AddNode();
        c.Add(new IdealVoltageSource("V1", n1, Circuit.Ground, 12));
        var chave = c.Add(new Switch("S1", n1, n2));
        var carga = c.Add(new Resistor("R1", n2, Circuit.Ground, 12));

        Assert.Equal(0, carga.Current.Magnitude, 9);

        chave.IsClosed = true;

        Assert.Equal(12 / 12.005, carga.Current.Real, 9);
    }

    [Fact]
    public void Fontes_ideais_em_paralelo_com_tensoes_diferentes_sao_rejeitadas()
    {
        var c = new Circuit();
        int n1 = c.AddNode();
        c.Add(new IdealVoltageSource("V1", n1, Circuit.Ground, 12));
        c.Add(new IdealVoltageSource("V2", n1, Circuit.Ground, 6));

        Assert.Throws<InvalidOperationException>(c.Solve);
    }
}
