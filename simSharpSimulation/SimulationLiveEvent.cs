using System.Text.Json.Serialization;

namespace simSharpSimulation
{
    // ROLLENWECHSEL - Nachricht vom Simulationskern an Darstellung und Auswertung.
    // PersonalId identifiziert die wirkliche Person auch nach einem Rollenwechsel.
    // ArbeitsplatzId bestimmt das konkrete Patientenziel; PersonalRolle bestimmt die ausgeuebte Aufgabe.
    // Die optionalen Zusatzfelder lassen bisherige Ereigniserzeuger weiterhin zu.
    public record SimulationLiveEvent(
        double Zeit,
        string EventTyp,
        int PatientId,
        string VonZustand,
        string ZuZustand,
        int? ArztId,
        int? SchwesterId,
        double BewegungsdauerMinuten = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PersonalId = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ArbeitsplatzId = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PersonalRolle = null
    );
}
