namespace Faisca.Eletrica.Tests;

public class GeneratorTests
{
    private static (Circuit Circuit, DcGenerator Generator, int Positive) Manivela(double rpm = 120)
    {
        var c = new Circuit();
        int n1 = c.AddNode();
        var gerador = c.Add(DcGenerator.FromRating("manivela", n1, Circuit.Ground, 14, 120, 0.4));
        gerador.SpeedRpm = rpm;
        return (c, gerador, n1);
    }

    [Fact]
    public void Em_vazio_a_tensao_e_a_fem_e_nao_ha_torque()
    {
        var (c, gerador, n1) = Manivela();

        Assert.Equal(14, c.Voltage(n1).Real, 6);
        Assert.Equal(0, gerador.Torque, 6);
    }

    [Fact]
    public void Tensao_proporcional_a_rotacao()
    {
        var (c, _, n1) = Manivela(rpm: 60);

        Assert.Equal(7, c.Voltage(n1).Real, 6);
    }

    [Fact]
    public void Potencia_mecanica_e_a_eletrica_entregue_mais_as_perdas_na_armadura()
    {
        var (c, gerador, n1) = Manivela();
        var carga = c.Add(new Resistor("carga", n1, Circuit.Ground, 6.6));

        double i = gerador.OutputCurrent;
        double perdas = i * i * gerador.ArmatureResistance;

        Assert.Equal(2, i, 6);
        Assert.Equal(carga.Power.Real + perdas, gerador.MechanicalPower, 6);
    }

    [Fact]
    public void Curto_deixa_a_manivela_pesada()
    {
        var (c, gerador, n1) = Manivela();
        c.Add(new Resistor("carga", n1, Circuit.Ground, 6.6));
        var curto = c.Add(new Switch("curto", n1, Circuit.Ground));

        double torqueComCarga = gerador.Torque;
        curto.IsClosed = true;
        double torqueEmCurto = gerador.Torque;

        Assert.True(torqueEmCurto > 10 * torqueComCarga);
    }
}
