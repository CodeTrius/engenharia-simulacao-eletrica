using System.Numerics;

namespace Faisca.Eletrica;

/// <summary>
/// Lâmpada incandescente com filamento de tungstênio. A resistência depende da temperatura do
/// filamento (fria, é cerca de 15 vezes menor: daí o pico de corrente ao ligar).
/// </summary>
/// <remarks>
/// Balanço térmico do filamento: C dT/dt = V²/R(T) − K(T⁴ − Tamb⁴), com R ∝ T^1,215 (tungstênio).
/// K e C saem dos dados nominais e da constante de tempo térmica. O fluxo luminoso e a vida útil
/// seguem as leis empíricas das incandescentes: fluxo ∝ V^3,4 e vida ∝ V^−13.
/// </remarks>
public sealed class IncandescentLamp : Passive
{
    /// <summary>Ponto de fusão do tungstênio, em K.</summary>
    public const double TungstenMeltingPoint = 3695;

    /// <summary>Expoente da resistividade do tungstênio com a temperatura absoluta (ρ ∝ T^n).</summary>
    public const double ResistanceExponent = 1.215;

    private const double KelvinOffset = 273.15;

    // Em regime, V² ∝ P·R ∝ T⁴·T^n, então T ∝ V^(2/(4+n)). As leis em V viram leis em T.
    private static readonly double TemperatureVoltageExponent = 2 / (4 + ResistanceExponent);
    private static readonly double FluxTemperatureExponent = 3.4 / TemperatureVoltageExponent;
    private static readonly double LifeTemperatureExponent = 13 / TemperatureVoltageExponent;

    private double _filamentTemperature = double.NaN;

    /// <param name="ratedFilamentTemperature">Temperatura do filamento na tensão nominal, em K.</param>
    /// <param name="thermalTimeConstant">Constante de tempo térmica do filamento quente, em s.</param>
    public IncandescentLamp(string name, int a, int b, double ratedVoltage, double ratedPower,
        double ratedLifeHours = 1000, double ratedFilamentTemperature = 2800, double thermalTimeConstant = 0.08)
        : base(name, a, b)
    {
        RatedVoltage = ratedVoltage;
        RatedPower = ratedPower;
        RatedLifeHours = ratedLifeHours;
        RatedFilamentTemperature = ratedFilamentTemperature;
        ThermalTimeConstant = thermalTimeConstant;
    }

    public double RatedVoltage { get; }
    public double RatedPower { get; }
    public double RatedLifeHours { get; }
    public double RatedFilamentTemperature { get; }
    public double ThermalTimeConstant { get; }

    /// <summary>Temperatura do filamento, em K. Começa na temperatura ambiente do circuito.</summary>
    public double FilamentTemperature
    {
        get => _filamentTemperature;
        set
        {
            _filamentTemperature = value;
            Invalidate();
        }
    }

    /// <summary>Fração da vida útil já consumida (1 = filamento rompe).</summary>
    public double Wear { get; private set; }

    public bool BurnedOut { get; private set; }

    /// <summary>Resistência do filamento quente, na tensão nominal, em Ω.</summary>
    public double HotResistance => RatedVoltage * RatedVoltage / RatedPower;

    public double Resistance => ResistanceAt(FilamentTemperature);

    /// <summary>Fluxo luminoso relativo ao nominal (1 = brilho nominal).</summary>
    public double RelativeLuminousFlux =>
        BurnedOut ? 0 : Math.Pow(FilamentTemperature / RatedFilamentTemperature, FluxTemperatureExponent);

    private double ResistanceAt(double temperature) =>
        HotResistance * Math.Pow(temperature / RatedFilamentTemperature, ResistanceExponent);

    protected override void OnAttached(Circuit circuit)
    {
        if (double.IsNaN(_filamentTemperature)) _filamentTemperature = circuit.AmbientTemperature + KelvinOffset;
    }

    protected override Complex Admittance(double omega) => BurnedOut ? Complex.Zero : 1 / Resistance;

    protected internal override void Advance(StepContext context)
    {
        double ambient = context.AmbientTemperature + KelvinOffset;
        if (BurnedOut)
        {
            _filamentTemperature = ambient;
            return;
        }

        // A tensão do início do passo é mantida: a lâmpada é a carga dominante do seu ramo.
        double v2 = context.VoltageAcross(A, B).Magnitude;
        v2 *= v2;
        double tr = RatedFilamentTemperature;
        double radiation = RatedPower / (Math.Pow(tr, 4) - Math.Pow(ambient, 4));
        double capacity = 4 * RatedPower * ThermalTimeConstant / tr;
        double lifeSeconds = RatedLifeHours * 3600;

        double t = _filamentTemperature;
        double elapsed = 0;
        while (elapsed < context.Dt)
        {
            double heating = v2 / ResistanceAt(t) - radiation * (Math.Pow(t, 4) - Math.Pow(ambient, 4));
            double rate = heating / capacity;
            double h = Math.Min(context.Dt - elapsed, ThermalTimeConstant / 10);
            if (Math.Abs(rate) * h > 10) h = 10 / Math.Abs(rate);
            h = Math.Max(h, 1e-7);

            t = Math.Max(t + rate * h, ambient);
            Wear += h / lifeSeconds * Math.Pow(t / tr, LifeTemperatureExponent);
            elapsed += h;

            if (t >= TungstenMeltingPoint)
            {
                BurnOut(context, Math.Min(elapsed, context.Dt), $"{Name}: o filamento fundiu ({Math.Sqrt(v2):0.#} V numa lâmpada de {RatedVoltage} V).");
                return;
            }
            if (Wear >= 1)
            {
                BurnOut(context, Math.Min(elapsed, context.Dt), $"{Name}: o filamento rompeu no fim da vida útil.");
                return;
            }
        }
        _filamentTemperature = t;
    }

    private void BurnOut(StepContext context, double offset, string message)
    {
        BurnedOut = true;
        _filamentTemperature = context.AmbientTemperature + KelvinOffset;
        context.Raise(this, SimulationEventKind.FilamentBurnedOut, offset, message);
    }
}
