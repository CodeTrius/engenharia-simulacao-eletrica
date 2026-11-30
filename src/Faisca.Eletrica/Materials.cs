namespace Faisca.Eletrica;

/// <summary>Propriedades do cobre recozido (IEC 60028).</summary>
public static class Copper
{
    /// <summary>Resistividade a 20 °C, em Ω·m.</summary>
    public const double Resistivity20 = 1.7241e-8;

    /// <summary>Coeficiente de temperatura da resistência a 20 °C, em 1/K.</summary>
    public const double TemperatureCoefficient20 = 0.00393;

    /// <summary>
    /// Capacidade térmica volumétrica, em J/(m³·K). É o valor usado na dedução do fator k = 115
    /// da NBR 5410 / IEC 60364-5-54 para cobre com PVC.
    /// </summary>
    public const double VolumetricHeatCapacity = 3.45e6;

    /// <summary>Ponto de fusão, em °C.</summary>
    public const double MeltingPoint = 1085.0;
}

/// <param name="MaxContinuousTemperature">Temperatura máxima em serviço contínuo, em °C.</param>
/// <param name="MaxShortCircuitTemperature">Temperatura máxima em curto-circuito, em °C. Acima dela a isolação falha.</param>
public sealed record Insulation(string Name, double MaxContinuousTemperature, double MaxShortCircuitTemperature)
{
    /// <summary>PVC, seções até 300 mm² (NBR 5410).</summary>
    public static Insulation Pvc { get; } = new("PVC", 70, 160);
}

/// <summary>Bitola comercial de cabo de cobre flexível (classe 5) com isolação de PVC.</summary>
/// <param name="CrossSection">Seção nominal, em mm².</param>
/// <param name="ResistancePerKm">Resistência máxima em CC a 20 °C, em Ω/km (IEC 60228, classe 5).</param>
/// <param name="Ampacity">
/// Capacidade de condução de corrente, em A: NBR 5410, tabela 36, método B1
/// (eletroduto sobre parede), 2 condutores carregados, PVC 70 °C, ambiente 30 °C.
/// </param>
public sealed record WireGauge(double CrossSection, double ResistancePerKm, double Ampacity)
{
    /// <summary>Temperatura ambiente de referência das tabelas de capacidade de corrente, em °C.</summary>
    public const double ReferenceAmbientTemperature = 30.0;

    public double ResistancePerMeter20 => ResistancePerKm / 1000.0;

    /// <summary>
    /// Seção efetiva de cobre, em m², deduzida da resistência real do cabo. Cabos encordoados têm
    /// resistência um pouco maior que ρ/S nominal; o volume de cobre que esquenta é este.
    /// </summary>
    public double EffectiveCopperArea => Copper.Resistivity20 / ResistancePerMeter20;

    public static IReadOnlyList<WireGauge> All { get; } =
    [
        new(0.5, 39.0, 9),
        new(0.75, 26.0, 11),
        new(1.0, 19.5, 14),
        new(1.5, 13.3, 17.5),
        new(2.5, 7.98, 24),
        new(4, 4.95, 32),
        new(6, 3.30, 41),
        new(10, 1.91, 57),
        new(16, 1.21, 76),
        new(25, 0.780, 101),
    ];

    public static WireGauge FromCrossSection(double crossSection) =>
        All.FirstOrDefault(g => g.CrossSection == crossSection)
        ?? throw new ArgumentException($"Não há bitola comercial de {crossSection} mm² na tabela.");

    public override string ToString() => $"{CrossSection} mm²";
}

/// <summary>dT/dt = A + B·T com coeficientes constantes no passo; solução exata (estável para qualquer passo).</summary>
internal readonly record struct LinearOde(double A, double B)
{
    public double Evaluate(double initial, double t)
    {
        double slope = A + B * initial;
        double x = B * t;
        double factor = Math.Abs(x) < 1e-8 ? t * (1 + x / 2) : (Math.Exp(x) - 1) / B;
        return initial + slope * factor;
    }

    /// <summary>Tempo para subir de <paramref name="initial"/> até <paramref name="target"/>, ou null se não chega.</summary>
    public double? TimeToReach(double initial, double target)
    {
        if (initial >= target) return 0;
        double slope = A + B * initial;
        if (slope <= 0) return null;
        double delta = target - initial;
        if (Math.Abs(B) < 1e-15) return delta / slope;
        double arg = 1 + B * delta / slope;
        return arg <= 0 ? null : Math.Log(arg) / B;
    }
}
