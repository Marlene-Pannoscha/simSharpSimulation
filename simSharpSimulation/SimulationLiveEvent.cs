namespace simSharpSimulation
{
    public record SimulationLiveEvent(
        double Zeit,
        string EventTyp,
        int PatientId,
        string VonZustand,
        string ZuZustand,
        int? ArztId,
        int? SchwesterId,
        double BewegungsdauerMinuten = 0,
        string? PersonalId = null,
        string? ArbeitsplatzId = null,
        string? PersonalRolle = null
    );
}
