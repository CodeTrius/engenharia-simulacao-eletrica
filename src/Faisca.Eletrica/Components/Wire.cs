using System.Numerics;

namespace Faisca.Eletrica;

/// <summary>
/// Um condutor de cobre isolado entre A e B. A resistência sobe com a temperatura; a temperatura
/// segue o balanço entre o calor Joule (I²R) e a dissipação para o ambiente.
/// </summary>
/// <remarks>
/// Modelo térmico de um nó por metro de condutor (a temperatura não depende do comprimento):
/// C' dT/dt = I²·r(T) − (T − Tamb)/R'th.
/// C' é a capacidade térmica do cobre. R'th é calibrada pela própria norma: com a corrente igual à
/// capacidade de condução e ambiente de 30 °C, o condutor estabiliza na temperatura máxima contínua
/// da isolação. Com isso, o aquecimento adiabático em curto reproduz o fator k = 115 e o efeito da
/// temperatura ambiente reproduz os fatores de correção da tabela 40 da NBR 5410.
/// </remarks>
public sealed class Wire : Passive
{
    private double _temperature = double.NaN;

    /// <param name="length">Comprimento do condutor, em m.</param>
    public Wire(string name, int a, int b, WireGauge gauge, double length, Insulation? insulation = null)
        : base(name, a, b)
    {
        if (length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
        Gauge = gauge;
        Length = length;
        Insulation = insulation ?? Insulation.Pvc;
    }

    public WireGauge Gauge { get; }
    public double Length { get; }
    public Insulation Insulation { get; }

    /// <summary>Temperatura do condutor, em °C. Começa na temperatura ambiente do circuito.</summary>
    public double Temperature
    {
        get => _temperature;
        set
        {
            _temperature = value;
            Invalidate();
        }
    }

    public bool InsulationFailed { get; private set; }
    public bool IsMelted { get; private set; }

    /// <summary>Acima da temperatura máxima contínua da isolação.</summary>
    public bool IsOverloaded => Temperature > Insulation.MaxContinuousTemperature;

    /// <summary>Resistência na temperatura atual, em Ω.</summary>
    public double Resistance => Length * ResistancePerMeter(Temperature);

    public double ResistancePerMeter(double temperature) =>
        Gauge.ResistancePerMeter20 * (1 + Copper.TemperatureCoefficient20 * (temperature - 20));

    /// <summary>C', em J/(K·m).</summary>
    public double ThermalCapacityPerMeter => Copper.VolumetricHeatCapacity * Gauge.EffectiveCopperArea;

    /// <summary>R'th, em K·m/W.</summary>
    public double ThermalResistancePerMeter
    {
        get
        {
            double tMax = Insulation.MaxContinuousTemperature;
            double heatAtAmpacity = Gauge.Ampacity * Gauge.Ampacity * ResistancePerMeter(tMax);
            return (tMax - WireGauge.ReferenceAmbientTemperature) / heatAtAmpacity;
        }
    }

    protected override void OnAttached(Circuit circuit)
    {
        if (double.IsNaN(_temperature)) _temperature = circuit.AmbientTemperature;
    }

    protected override Complex Admittance(double omega) => IsMelted ? Complex.Zero : 1 / Resistance;

    protected internal override void Advance(StepContext context)
    {
        double current = IsMelted ? 0 : CurrentMagnitude(context);
        double i2r20 = current * current * Gauge.ResistancePerMeter20;
        double alpha = Copper.TemperatureCoefficient20;
        double c = ThermalCapacityPerMeter;
        double rth = ThermalResistancePerMeter;

        // r(T) é linear em T, então a EDO é linear e tem solução exata com a corrente do início do passo.
        var ode = new LinearOde(
            (i2r20 * (1 - 20 * alpha) + context.AmbientTemperature / rth) / c,
            (i2r20 * alpha - 1 / rth) / c);

        double start = _temperature;
        double end = ode.Evaluate(start, context.Dt);

        if (!InsulationFailed && end >= Insulation.MaxShortCircuitTemperature)
        {
            InsulationFailed = true;
            double at = ode.TimeToReach(start, Insulation.MaxShortCircuitTemperature) ?? context.Dt;
            context.Raise(this, SimulationEventKind.InsulationFailed, at,
                $"{Name}: isolação de {Insulation.Name} passou de {Insulation.MaxShortCircuitTemperature} °C ({current:0.#} A em {Gauge}).");
        }

        if (!IsMelted && end >= Copper.MeltingPoint)
        {
            IsMelted = true;
            double at = ode.TimeToReach(start, Copper.MeltingPoint) ?? context.Dt;
            context.Raise(this, SimulationEventKind.ConductorMelted, at,
                $"{Name}: o cobre fundiu ({current:0.#} A em {Gauge}) e o circuito abriu.");
            end = Copper.MeltingPoint;
        }

        _temperature = end;
    }
}
