using System.Numerics;

namespace Faisca.Eletrica;

/// <summary>
/// Uma rede elétrica: nós, componentes e o estado da simulação.
/// O nó 0 (<see cref="Ground"/>) é a referência de tensão.
/// </summary>
public sealed class Circuit
{
    public const int Ground = 0;

    /// <summary>
    /// Condutância mínima de cada nó para a referência, em S (o GMIN do SPICE).
    /// Mantém a matriz resolvível quando um trecho fica flutuando (chave aberta, fio rompido).
    /// </summary>
    public const double Gmin = 1e-12;

    private readonly List<string> _nodeNames = ["terra"];
    private readonly List<Component> _components = [];
    private readonly List<SimulationEvent> _events = [];
    private int _branchCount;
    private Complex[] _nodeVoltages = [Complex.Zero];
    private Complex[] _branchCurrents = [];
    private bool _solved;
    private double _frequency;

    /// <summary>Frequência da rede, em Hz. Zero é corrente contínua.</summary>
    public double Frequency
    {
        get => _frequency;
        set
        {
            _frequency = value;
            Invalidate();
        }
    }

    public double Omega => 2 * Math.PI * Frequency;

    /// <summary>Temperatura ambiente, em °C. O padrão é a referência da NBR 5410 (30 °C).</summary>
    public double AmbientTemperature { get; set; } = WireGauge.ReferenceAmbientTemperature;

    /// <summary>Tempo simulado, em s.</summary>
    public double Time { get; private set; }

    public int NodeCount => _nodeNames.Count;
    public IReadOnlyList<Component> Components => _components;
    public IReadOnlyList<SimulationEvent> Events => _events;

    public int AddNode(string? name = null)
    {
        _nodeNames.Add(name ?? $"n{_nodeNames.Count}");
        Invalidate();
        return _nodeNames.Count - 1;
    }

    public string NodeName(int node) => _nodeNames[node];

    public T Add<T>(T component) where T : Component
    {
        foreach (int node in component.Nodes)
        {
            if (node < 0 || node >= NodeCount)
                throw new ArgumentException($"{component.Name}: o nó {node} não existe neste circuito.");
        }
        component.Attach(this, _branchCount);
        _branchCount += component.BranchCount;
        _components.Add(component);
        Invalidate();
        return component;
    }

    /// <summary>Tensão do nó em relação à referência (fasor eficaz; em CC, só a parte real).</summary>
    public Complex Voltage(int node)
    {
        EnsureSolved();
        return _nodeVoltages[node];
    }

    public Complex VoltageBetween(int a, int b) => Voltage(a) - Voltage(b);

    internal Complex BranchCurrent(int branch)
    {
        EnsureSolved();
        return _branchCurrents[branch];
    }

    // Leitura sem re-resolver: durante um passo, todos os componentes enxergam a solução do início do passo.
    internal Complex RawVoltage(int node) => _nodeVoltages[node];
    internal Complex RawBranchCurrent(int branch) => _branchCurrents[branch];

    internal void Invalidate() => _solved = false;

    private void EnsureSolved()
    {
        if (!_solved) Solve();
    }

    public void Solve()
    {
        var system = new MnaSystem(NodeCount, _branchCount);
        for (int node = 1; node < NodeCount; node++)
            system.AddAdmittance(node, Ground, Gmin);
        foreach (var component in _components)
            component.Stamp(system, Omega);

        var x = system.Solve();
        _nodeVoltages = new Complex[NodeCount];
        Array.Copy(x, 0, _nodeVoltages, 1, NodeCount - 1);
        _branchCurrents = new Complex[_branchCount];
        Array.Copy(x, NodeCount - 1, _branchCurrents, 0, _branchCount);
        _solved = true;
    }

    /// <summary>
    /// Avança a simulação em <paramref name="dt"/> segundos: cada componente evolui seu estado
    /// (temperaturas, desgaste) a partir da solução do início do passo, e o circuito é resolvido de novo.
    /// </summary>
    /// <returns>Os eventos ocorridos neste passo.</returns>
    public IReadOnlyList<SimulationEvent> Step(double dt)
    {
        if (dt <= 0) throw new ArgumentOutOfRangeException(nameof(dt), "O passo precisa ser positivo.");
        EnsureSolved();

        int firstEvent = _events.Count;
        var context = new StepContext(this, dt);
        foreach (var component in _components)
            component.Advance(context);

        Time += dt;
        Solve();
        return _events.GetRange(firstEvent, _events.Count - firstEvent);
    }

    /// <summary>Executa passos de <paramref name="dt"/> até completar <paramref name="duration"/> segundos.</summary>
    public IReadOnlyList<SimulationEvent> Run(double duration, double dt)
    {
        int firstEvent = _events.Count;
        double end = Time + duration;
        while (Time < end - 1e-12)
            Step(Math.Min(dt, end - Time));
        return _events.GetRange(firstEvent, _events.Count - firstEvent);
    }

    internal void Raise(SimulationEvent simulationEvent) => _events.Add(simulationEvent);
}
