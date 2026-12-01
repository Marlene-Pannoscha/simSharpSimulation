namespace PraxisSimulation.Core;

internal sealed record Arbeitsplatz(string Id, string RaumId, string Rolle);
internal sealed record Personaleinsatz(string PersonId, string Rolle);
internal sealed record Arbeitsplatzbelegung(string PersonId, string PlatzId, string Rolle, int KernNummer);
internal sealed record Behandlungsraum(string Id, string Rolle);
internal sealed record UmbauBesetzung(string Rolle, string? PlatzId);
internal sealed record UmbauPlan(
    string[] VerbleibendePersonen, Dictionary<string, string> ErhaltenePlaetze, UmbauBesetzung[] ZusaetzlichePersonen);

internal static class Arbeitsplatzplanung
{
    private static readonly string[] Rollen = ["Rezeption", "Schwester", "Arzt"];

    internal static IReadOnlyList<Arbeitsplatzbelegung> Plane(
        IReadOnlyList<Personaleinsatz> personen, IReadOnlyList<Arbeitsplatz> plaetze,
        IReadOnlyDictionary<string, string> festePlaetze)
    {
        var nachId = new Dictionary<string, Arbeitsplatz>(StringComparer.Ordinal);
        foreach (var platz in plaetze)
            if (platz.Id.Length == 0 || !nachId.TryAdd(platz.Id, platz))
                throw new ArgumentException($"Fehlende oder doppelte Arbeitsplatz-ID: {platz.Id}");

        var reserviert = Reserviere(personen, nachId, festePlaetze);
        var ergebnis = new List<Arbeitsplatzbelegung>(personen.Count);
        foreach (string rolle in Rollen)
        {
            var einsaetze = personen.Where(p => p.Rolle == rolle).ToArray();
            var passende = plaetze.Where(p => p.Rolle == rolle).ToArray();
            if (einsaetze.Length > passende.Length)
                throw new ArgumentException($"{rolle}: {einsaetze.Length} Personen aus der Simulation, aber nur {passende.Length} passende Arbeitsplaetze im Godot-Layout. Bitte die Raumdateien erweitern.");

            var freie = new Queue<Arbeitsplatz>(passende.Where(p => !reserviert.Contains(p.Id)));
            for (int index = 0; index < einsaetze.Length; index++)
            {
                string id = einsaetze[index].PersonId;
                string platzId = festePlaetze.TryGetValue(id, out string? fest) ? fest : freie.Dequeue().Id;
                ergebnis.Add(new Arbeitsplatzbelegung(id, platzId, rolle, index + 1));
            }
        }
        return ergebnis;
    }

    private static HashSet<string> Reserviere(IReadOnlyList<Personaleinsatz> personen,
        IReadOnlyDictionary<string, Arbeitsplatz> plaetze, IReadOnlyDictionary<string, string> festePlaetze)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var reserviert = new HashSet<string>(StringComparer.Ordinal);
        foreach (var person in personen)
        {
            if (person.PersonId.Length == 0 || !ids.Add(person.PersonId) || !Rollen.Contains(person.Rolle))
                throw new ArgumentException($"Ungueltiger Personaleinsatz: {person.PersonId} / {person.Rolle}");
            if (festePlaetze.TryGetValue(person.PersonId, out string? platzId) &&
                (!plaetze.TryGetValue(platzId, out var platz) || platz.Rolle != person.Rolle || !reserviert.Add(platzId)))
                throw new ArgumentException($"Ungueltige oder doppelte Personalzuordnung: {person.PersonId} / {platzId}");
        }
        return reserviert;
    }

    internal static UmbauPlan PlaneUmbau(IReadOnlyList<Behandlungsraum> vorher,
        IReadOnlyList<Behandlungsraum> nachher, IReadOnlyList<Arbeitsplatz> altePlaetze,
        IReadOnlyList<Arbeitsplatz> plaetze, IReadOnlyList<(Personaleinsatz Einsatz, string PlatzId)> aktiv)
    {
        var alteRaumIds = vorher.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var neueRaumIds = nachher.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var (verbleibend, erhaltenePlaetze) = ErmittleBestand(altePlaetze, plaetze, aktiv, neueRaumIds);
        var zusaetzlich = new List<UmbauBesetzung>();
        foreach (var raum in nachher.Where(r => IstBehandlungsrolle(r.Rolle) && !alteRaumIds.Contains(r.Id)))
        {
            var platz = plaetze.FirstOrDefault(p => p.RaumId == raum.Id && p.Rolle == raum.Rolle)
                ?? throw new ArgumentException($"Neuer Raum braucht einen passenden Arbeitsplatz: {raum.Id}");
            zusaetzlich.Add(new UmbauBesetzung(raum.Rolle, platz.Id));
        }

        foreach (string rolle in Rollen)
            if (!verbleibend.Any(p => p.Rolle == rolle) && !zusaetzlich.Any(p => p.Rolle == rolle))
                zusaetzlich.Add(new UmbauBesetzung(rolle, null));

        return new UmbauPlan(verbleibend.Select(p => p.PersonId).ToArray(), erhaltenePlaetze, zusaetzlich.ToArray());
    }

    private static (List<Personaleinsatz> Personen, Dictionary<string, string> Plaetze) ErmittleBestand(
        IReadOnlyList<Arbeitsplatz> altePlaetze, IReadOnlyList<Arbeitsplatz> neuePlaetze,
        IReadOnlyList<(Personaleinsatz Einsatz, string PlatzId)> aktiv, HashSet<string> neueRaumIds)
    {
        var vorher = altePlaetze.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var nachher = neuePlaetze.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var personen = new List<Personaleinsatz>(aktiv.Count);
        var plaetze = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (person, platzId) in aktiv)
        {
            string raumId = vorher.GetValueOrDefault(platzId)?.RaumId ?? "";
            if (IstBehandlungsrolle(person.Rolle) && !neueRaumIds.Contains(raumId))
                continue;
            personen.Add(person);
            if (nachher.TryGetValue(platzId, out var platz) && platz.RaumId == raumId)
                plaetze.Add(person.PersonId, platzId);
        }

        return (personen, plaetze);
    }

    private static bool IstBehandlungsrolle(string rolle) => rolle is "Arzt" or "Schwester";
}
