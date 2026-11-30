using System.Numerics;

namespace Faisca.Eletrica;

/// <summary>
/// Dínamo de ímã permanente (gerador de manivela, moinho, roda d'água): E = Ke·ω, com resistência
/// de armadura Ra. Visto pelo circuito, é a fonte E em série com Ra (montada como equivalente de Norton).
/// </summary>
/// <remarks>
/// O torque resistente na manivela é Kt·I, com Kt = Ke em unidades SI. Mais carga ou um curto deixam
/// a manivela mais pesada: a potência mecânica E·I é a potência elétrica entregue mais as perdas I²Ra.
/// </remarks>
public sealed class DcGenerator : TwoTerminal
{
    private double _speed;

    /// <param name="positive">Terminal positivo (A).</param>
    /// <param name="negative">Terminal negativo (B).</param>
    /// <param name="emfConstant">Ke, em V·s/rad.</param>
    /// <param name="armatureResistance">Ra, em Ω.</param>
    public DcGenerator(string name, int positive, int negative, double emfConstant, double armatureResistance)
        : base(name, positive, negative)
    {
        if (armatureResistance <= 0) throw new ArgumentOutOfRangeException(nameof(armatureResistance));
        EmfConstant = emfConstant;
        ArmatureResistance = armatureResistance;
    }

    /// <summary>Cria a partir da tensão em vazio numa rotação conhecida.</summary>
    public static DcGenerator FromRating(string name, int positive, int negative,
        double openCircuitVoltage, double atRpm, double armatureResistance) =>
        new(name, positive, negative, openCircuitVoltage / RpmToRadPerSecond(atRpm), armatureResistance);

    public double EmfConstant { get; }
    public double ArmatureResistance { get; }

    /// <summary>Velocidade do eixo, em rad/s.</summary>
    public double Speed
    {
        get => _speed;
        set
        {
            _speed = value;
            Invalidate();
        }
    }

    public double SpeedRpm
    {
        get => Speed * 60 / (2 * Math.PI);
        set => Speed = RpmToRadPerSecond(value);
    }

    /// <summary>Força eletromotriz, em V.</summary>
    public double Emf => EmfConstant * Speed;

    /// <summary>Corrente entregue ao circuito externo, saindo pelo terminal +, em A.</summary>
    public double OutputCurrent => (Emf - Voltage.Real) / ArmatureResistance;

    /// <summary>Torque resistente no eixo, em N·m.</summary>
    public double Torque => EmfConstant * OutputCurrent;

    /// <summary>Potência mecânica absorvida no eixo, em W.</summary>
    public double MechanicalPower => Torque * Speed;

    protected internal override void Stamp(MnaSystem system, double omega)
    {
        system.AddAdmittance(A, B, 1 / ArmatureResistance);
        system.AddCurrentSource(A, B, Emf / ArmatureResistance);
    }

    private static double RpmToRadPerSecond(double rpm) => rpm * 2 * Math.PI / 60;
}
