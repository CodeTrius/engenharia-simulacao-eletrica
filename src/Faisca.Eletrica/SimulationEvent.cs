namespace Faisca.Eletrica;

public enum SimulationEventKind
{
    /// <summary>A isolação passou do limite de curto-circuito e deixou de isolar.</summary>
    InsulationFailed,

    /// <summary>O condutor fundiu e abriu o circuito.</summary>
    ConductorMelted,

    /// <summary>O filamento rompeu (fusão do tungstênio ou fim da vida útil).</summary>
    FilamentBurnedOut,
}

/// <param name="Time">Instante do evento, em s de simulação.</param>
public sealed record SimulationEvent(double Time, Component Source, SimulationEventKind Kind, string Message);
