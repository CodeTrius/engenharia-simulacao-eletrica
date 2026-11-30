using System.Numerics;

namespace Faisca.Eletrica;

public sealed class Resistor : Passive
{
    public Resistor(string name, int a, int b, double resistance) : base(name, a, b)
    {
        if (resistance <= 0) throw new ArgumentOutOfRangeException(nameof(resistance));
        Resistance = resistance;
    }

    public double Resistance { get; }

    protected override Complex Admittance(double omega) => 1 / Resistance;
}

/// <summary>Chave (interruptor) de um polo. Fechada, tem a resistência de contato.</summary>
public sealed class Switch : Passive
{
    private bool _isClosed;

    public Switch(string name, int a, int b, bool closed = false, double contactResistance = 0.005)
        : base(name, a, b)
    {
        _isClosed = closed;
        ContactResistance = contactResistance;
    }

    /// <summary>Resistência de contato com a chave fechada, em Ω.</summary>
    public double ContactResistance { get; }

    public bool IsClosed
    {
        get => _isClosed;
        set
        {
            if (_isClosed == value) return;
            _isClosed = value;
            Invalidate();
        }
    }

    public void Toggle() => IsClosed = !IsClosed;

    protected override Complex Admittance(double omega) => IsClosed ? 1 / ContactResistance : Complex.Zero;
}

/// <summary>Fonte de tensão ideal (resistência interna nula). Para fontes reais, prefira uma com resistência interna.</summary>
public sealed class IdealVoltageSource : TwoTerminal
{
    private Complex _value;

    /// <param name="plus">Terminal positivo (A).</param>
    /// <param name="minus">Terminal negativo (B).</param>
    /// <param name="value">Tensão eficaz (fasor) ou CC, em V.</param>
    public IdealVoltageSource(string name, int plus, int minus, Complex value) : base(name, plus, minus) =>
        _value = value;

    public Complex Value
    {
        get => _value;
        set
        {
            _value = value;
            Invalidate();
        }
    }

    protected internal override int BranchCount => 1;

    protected internal override void Stamp(MnaSystem system, double omega) =>
        system.AddVoltageSource(FirstBranch, A, B, Value);

    /// <summary>Corrente entregue ao circuito externo, saindo pelo terminal +.</summary>
    public Complex OutputCurrent => -RequireCircuit().BranchCurrent(FirstBranch);
}

/// <summary>Fonte de corrente ideal. Empurra a corrente para fora do terminal + e a recebe de volta pelo −.</summary>
public sealed class CurrentSource : TwoTerminal
{
    private Complex _value;

    public CurrentSource(string name, int plus, int minus, Complex value) : base(name, plus, minus) =>
        _value = value;

    public Complex Value
    {
        get => _value;
        set
        {
            _value = value;
            Invalidate();
        }
    }

    protected internal override void Stamp(MnaSystem system, double omega) =>
        system.AddCurrentSource(A, B, Value);
}
