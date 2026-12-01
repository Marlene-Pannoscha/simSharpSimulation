using System;
using System.Collections.Generic;
using System.Linq;

namespace simSharpSimulation;

public sealed record PersonalArbeitsplatz(string Id, string Rolle, string RaumId, double X, double Z);
public sealed record PersonalWegpunkt(double X, double Z);
public sealed record PersonalWeg(string VonId, string NachId, IReadOnlyList<PersonalWegpunkt> Punkte);

/// <summary>Unveraenderliche Eingabe eines Laufs: ausschliesslich eingestellte Personen und Layoutdaten.</summary>
public sealed class PersonalEinsatzplan
{
    public IReadOnlyList<PersonalDefinition> Personen { get; }
    public IReadOnlyList<PersonalArbeitsplatz> Arbeitsplaetze { get; }
    public IReadOnlyDictionary<string, string> Startplaetze { get; }
    public double MeterProSekunde { get; }
    private readonly Dictionary<(string, string), IReadOnlyList<PersonalWegpunkt>> wege = new();

    public PersonalEinsatzplan(IEnumerable<PersonalDefinition> personen, IEnumerable<PersonalArbeitsplatz> plaetze,
        IReadOnlyDictionary<string, string> startplaetze, IEnumerable<PersonalWeg>? laufwege = null,
        double meterProSekunde = 1.2)
    {
        ArgumentNullException.ThrowIfNull(personen);
        ArgumentNullException.ThrowIfNull(plaetze);
        ArgumentNullException.ThrowIfNull(startplaetze);
        var p = personen.ToArray();
        var a = plaetze.ToArray();
        if (p.Length == 0 || p.Any(x => x is null) || p.Select(x => x.Id).Distinct().Count() != p.Length)
            throw new ArgumentException("Eingestellte Personen brauchen eindeutige IDs.");
        if (a.Length == 0 || a.Any(x => x is null || string.IsNullOrWhiteSpace(x.Id) ||
            !double.IsFinite(x.X) || !double.IsFinite(x.Z)) || a.Select(x => x.Id).Distinct().Count() != a.Length)
            throw new ArgumentException("Arbeitsplaetze brauchen eindeutige IDs und endliche Koordinaten.");
        foreach (var platz in a) PersonalDefinition.PruefeRolle(platz.Rolle);
        var nachId = a.ToDictionary(x => x.Id);
        if (startplaetze.Count != p.Length || startplaetze.Values.Distinct().Count() != p.Length ||
            p.Any(x => !startplaetze.TryGetValue(x.Id, out var id) || !nachId.TryGetValue(id, out var platz) ||
                !x.Qualifikationen.Contains(platz.Rolle)))
            throw new ArgumentException("Jede eingestellte Person braucht genau einen passenden Startplatz.");
        if (!double.IsFinite(meterProSekunde) || meterProSekunde <= 0)
            throw new ArgumentException("Die Personalgeschwindigkeit muss positiv und endlich sein.");
        Personen = Array.AsReadOnly(p);
        Arbeitsplaetze = Array.AsReadOnly(a);
        Startplaetze = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            startplaetze.ToDictionary(x => x.Key, x => x.Value));
        MeterProSekunde = meterProSekunde;
        foreach (var weg in laufwege ?? Array.Empty<PersonalWeg>())
        {
            if (!nachId.TryGetValue(weg.VonId, out var von) || !nachId.TryGetValue(weg.NachId, out var nach))
                throw new ArgumentException("Ein Personalweg verweist auf einen unbekannten Arbeitsplatz.");
            var punkte = weg.Punkte.ToArray();
            if (punkte.Length < 2 || punkte.Any(x => !double.IsFinite(x.X) || !double.IsFinite(x.Z)) ||
                Abstand(punkte[0], new(von.X, von.Z)) > 0.001 ||
                Abstand(punkte[^1], new(nach.X, nach.Z)) > 0.001)
                throw new ArgumentException("Personalwege muessen am angegebenen Arbeitsplatz beginnen und enden.");
            if (!wege.TryAdd((weg.VonId, weg.NachId), Array.AsReadOnly(punkte)))
                throw new ArgumentException("Doppelter Personalweg.");
        }
        // Ohne Wegeingabe gilt fuer reine Kerntests ein direkter Weg. Bei Layoutdaten
        // muss die gesamte Wegematrix vorhanden sein; fehlende Wege sind kein Teleport.
        if (wege.Count > 0 && a.Any(von => a.Any(nach => von.Id != nach.Id && !wege.ContainsKey((von.Id, nach.Id)))))
            throw new ArgumentException("Die Personal-Wegematrix ist unvollstaendig.");
    }

    internal IReadOnlyList<PersonalWegpunkt> Weg(string vonId, string nachId)
    {
        if (wege.TryGetValue((vonId, nachId), out var punkte)) return punkte;
        var von = Arbeitsplaetze.Single(x => x.Id == vonId);
        var nach = Arbeitsplaetze.Single(x => x.Id == nachId);
        return new[] { new PersonalWegpunkt(von.X, von.Z), new PersonalWegpunkt(nach.X, nach.Z) };
    }

    internal static double Abstand(PersonalWegpunkt a, PersonalWegpunkt b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));

    internal static PersonalEinsatzplan OhneLayout(IEnumerable<PersonalDefinition> personen)
    {
        var p = personen.ToArray();
        var a = p.SelectMany(x => x.Qualifikationen.Select(r =>
            new PersonalArbeitsplatz(x.Id + "/" + r, r, r, 0, 0))).ToArray();
        return new(p, a, p.ToDictionary(x => x.Id, x => x.Id + "/" + x.Stammrolle));
    }
}
