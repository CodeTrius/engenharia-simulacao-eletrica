using System.Numerics;

namespace Faisca.Eletrica;

public abstract class Component
{
    protected Component(string name) => Name = name;

    public string Name { get; }
    public Circuit? Circuit { get; private set; }

    /// <summary>Nós a que o componente está ligado.</summary>
    protected internal abstract IEnumerable<int> Nodes { get; }

    /// <summary>Quantas correntes de ramo (fontes de tensão ideais) o componente acrescenta à MNA.</summary>
    protected internal virtual int BranchCount => 0;

    /// <summary>Índice da primeira corrente de ramo deste componente.</summary>
    protected int FirstBranch { get; private set; }

    internal void Attach(Circuit circuit, int firstBranch)
    {
        if (Circuit is not null)
            throw new InvalidOperationException($"{Name} já pertence a um circuito.");
        Circuit = circuit;
        FirstBranch = firstBranch;
        OnAttached(circuit);
    }

    protected virtual void OnAttached(Circuit circuit) { }

    /// <summary>Escreve a contribuição do componente na MNA, com o estado atual.</summary>
    protected internal abstract void Stamp(MnaSystem system, double omega);

    /// <summary>Evolui o estado interno (térmico, mecânico, desgaste) durante um passo de tempo.</summary>
    protected internal virtual void Advance(StepContext context) { }

    protected Circuit RequireCircuit() =>
        Circuit ?? throw new InvalidOperationException($"{Name} ainda não foi adicionado a um circuito.");

    /// <summary>Avisa o circuito de que a solução atual deixou de valer (chave acionada, parâmetro alterado).</summary>
    protected void Invalidate() => Circuit?.Invalidate();
}

/// <summary>Componente de dois terminais, A e B.</summary>
public abstract class TwoTerminal : Component
{
    protected TwoTerminal(string name, int a, int b) : base(name)
    {
        A = a;
        B = b;
    }

    public int A { get; }
    public int B { get; }

    protected internal override IEnumerable<int> Nodes => [A, B];

    /// <summary>Tensão V(A) − V(B).</summary>
    public Complex Voltage => RequireCircuit().VoltageBetween(A, B);
}

/// <summary>Elemento passivo descrito por uma admitância entre A e B.</summary>
public abstract class Passive : TwoTerminal
{
    protected Passive(string name, int a, int b) : base(name, a, b) { }

    /// <summary>Admitância no estado atual, em S. Zero significa circuito aberto.</summary>
    protected abstract Complex Admittance(double omega);

    protected internal override void Stamp(MnaSystem system, double omega)
    {
        var y = Admittance(omega);
        if (y != Complex.Zero) system.AddAdmittance(A, B, y);
    }

    /// <summary>Corrente de A para B através do elemento.</summary>
    public Complex Current => Admittance(RequireCircuit().Omega) * Voltage;

    /// <summary>Potência complexa absorvida, S = V·I*. A parte real é a potência ativa, em W.</summary>
    public Complex Power => Voltage * Complex.Conjugate(Current);

    /// <summary>Corrente no início do passo, em valor eficaz (A).</summary>
    protected double CurrentMagnitude(StepContext context) =>
        (Admittance(context.Omega) * context.VoltageAcross(A, B)).Magnitude;
}

/// <summary>O que um componente enxerga durante um passo: a solução do início do passo e o ambiente.</summary>
public sealed class StepContext
{
    private readonly Circuit _circuit;

    internal StepContext(Circuit circuit, double dt)
    {
        _circuit = circuit;
        Dt = dt;
    }

    public double Dt { get; }
    public double StartTime => _circuit.Time;
    public double Omega => _circuit.Omega;

    /// <summary>Temperatura ambiente, em °C.</summary>
    public double AmbientTemperature => _circuit.AmbientTemperature;

    public Complex VoltageAcross(int a, int b) => _circuit.RawVoltage(a) - _circuit.RawVoltage(b);
    public Complex BranchCurrent(int branch) => _circuit.RawBranchCurrent(branch);

    /// <summary>Registra um evento ocorrido <paramref name="offset"/> segundos depois do início do passo.</summary>
    public void Raise(Component source, SimulationEventKind kind, double offset, string message) =>
        _circuit.Raise(new SimulationEvent(StartTime + offset, source, kind, message));
}
