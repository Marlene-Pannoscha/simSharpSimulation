using System;
using System.Collections.Generic;
using System.Linq;
using SimSharp;

namespace simSharpSimulation;

/// <summary>Ein gemeinsamer Personalpool und eine Arbeitsplatzbelegung pro SimSharp-Tag.</summary>
public sealed class PersonalRollenPool
{
    private readonly Simulation env;
    private readonly PersonalEinsatzplan plan;
    private readonly Random zufall;
    private readonly double schichtende;
    private readonly Dictionary<string, LinkedList<PersonalLaufzeit>> freie = new(StringComparer.Ordinal)
    { ["Rezeption"] = new(), ["Schwester"] = new(), ["Arzt"] = new() };
    private readonly Dictionary<string, PersonalLaufzeit> personen;
    private readonly HashSet<string> belegtePlaetze = new(StringComparer.Ordinal);
    private readonly List<PersonalAnforderung> wartend = new();
    private long naechsteNummer;

    public int Anzahl => personen.Count;
    public int AnzahlWartend => wartend.Count;
    private double Jetzt => (env.Now - env.StartDate).TotalMinutes;

    public PersonalRollenPool(Simulation env, IEnumerable<PersonalDefinition> personen)
        : this(env, PersonalEinsatzplan.OhneLayout(personen), 0) { }

    public PersonalRollenPool(Simulation env, PersonalEinsatzplan plan, int seed,
        double schichtendeMinuten = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(plan);
        if (double.IsNaN(schichtendeMinuten) || schichtendeMinuten < 0)
            throw new ArgumentException("Ungueltiges Schichtende.");
        this.env = env;
        this.plan = plan;
        schichtende = schichtendeMinuten;
        zufall = new Random(seed);
        personen = plan.Personen.ToDictionary(p => p.Id, p => new PersonalLaufzeit(p,
            plan.Arbeitsplaetze.Single(a => a.Id == plan.Startplaetze[p.Id])));
        foreach (var person in personen.Values) Einreihen(person);
    }

    public IReadOnlyList<string> FreiePersonalIds(string rolle)
    {
        PersonalDefinition.PruefeRolle(rolle);
        return freie[rolle].Select(p => p.Id).ToArray();
    }

    public IReadOnlyList<string> FreieArbeitsplatzIds(string rolle) =>
        plan.Arbeitsplaetze.Where(p => p.Rolle == rolle && !belegtePlaetze.Contains(p.Id)).Select(p => p.Id).ToArray();

    // Kompatible numerische IDs fuer die bisherigen Trace-Auswertungen; die stabile ID bleibt zusaetzlich erhalten.
    internal int PersonalNummer(string id, string rolle) =>
        Array.FindIndex(plan.Personen.Where(p => p.Qualifikationen.Contains(rolle)).ToArray(), p => p.Id == id) + 1;

    public IReadOnlyList<PersonalMomentaufnahme> ZustaendeLesen(double minute) =>
        personen.Values.Select(p => p.Lesen(minute)).ToArray();

    public bool IstVerfuegbar(string rolle) =>
        Jetzt < schichtende && FreiePersonalIds(rolle).Count > 0 && FreieArbeitsplatzIds(rolle).Count > 0;

    public PersonalAnforderung Anfordern(string rolle, int prioritaet = 0, int patientId = 0)
    {
        PersonalDefinition.PruefeRolle(rolle);
        var anforderung = new PersonalAnforderung(this, env, rolle, prioritaet, naechsteNummer++, patientId);
        wartend.Add(anforderung);
        Zuweisen();
        return anforderung;
    }

    private void Einreihen(PersonalLaufzeit person)
    {
        foreach (string rolle in person.Definition.Qualifikationen) freie[rolle].AddLast(person);
    }

    private static int Rollenrang(string rolle) => rolle switch
    {
        "Arzt" => 0,
        "Schwester" => 1,
        "Rezeption" => 2,
        _ => throw new ArgumentException("Unbekannte Rolle: " + rolle)
    };

    private void Zuweisen()
    {
        if (Jetzt >= schichtende) return;
        // Nur aktuell ausfuehrbare Aufgaben werden zugeteilt. Rollenrang gilt vor
        // Patientenprioritaet; FIFO entscheidet bei Gleichstand innerhalb einer Rolle.
        foreach (var anforderung in wartend.OrderBy(a => Rollenrang(a.Rolle))
            .ThenBy(a => a.Prioritaet).ThenBy(a => a.Nummer).ToArray())
        {
            // Spezialisiertes Personal zuerst, um vielseitiges Personal verfuegbar
            // zu halten. Stabiles OrderBy erhaelt FIFO bei gleicher Faehigkeitenzahl.
            var person = freie[anforderung.Rolle]
                .OrderBy(p => p.Definition.Qualifikationen.Count).FirstOrDefault();
            var plaetze = plan.Arbeitsplaetze.Where(p => p.Rolle == anforderung.Rolle && !belegtePlaetze.Contains(p.Id)).ToArray();
            if (person is null || plaetze.Length == 0) continue;
            var platz = plaetze[zufall.Next(plaetze.Length)];
            foreach (string rolle in person.Definition.Qualifikationen) freie[rolle].Remove(person);
            wartend.Remove(anforderung);
            belegtePlaetze.Add(platz.Id);
            anforderung.Mitarbeiter = person;
            anforderung.Arbeitsplatz = platz;
            person.AktuelleRolle = anforderung.Rolle;
            person.PatientId = anforderung.PatientId;
            person.Aufgabe = anforderung.Rolle;
            person.Ziel = platz;
            person.Wegpunkte = plan.Weg(person.Standort.Id, platz.Id);
            double meter = 0;
            for (int i = 1; i < person.Wegpunkte.Count; i++)
                meter += PersonalEinsatzplan.Abstand(person.Wegpunkte[i - 1], person.Wegpunkte[i]);
            person.AbfahrtMinute = Jetzt;
            person.AnkunftMinute = Jetzt + meter / plan.MeterProSekunde / 60.0;
            person.Zustand = meter > 0.000001 ? PersonalStatus.Unterwegs : PersonalStatus.Beschaeftigt;
            anforderung.Ereignis.Succeed();
            if (person.Zustand == PersonalStatus.Unterwegs) env.Process(Ankommen(anforderung));
            else AnkunftAbschliessen(anforderung);
        }
    }

    private IEnumerable<Event> Ankommen(PersonalAnforderung anforderung)
    {
        yield return env.Timeout(TimeSpan.FromMinutes(Math.Max(0, anforderung.Mitarbeiter!.AnkunftMinute - Jetzt)));
        AnkunftAbschliessen(anforderung);
    }

    private void AnkunftAbschliessen(PersonalAnforderung anforderung)
    {
        var person = anforderung.Mitarbeiter!;
        person.Standort = anforderung.Arbeitsplatz!;
        person.Ziel = null;
        person.Zustand = PersonalStatus.Beschaeftigt;
        anforderung.Ankunft.Succeed();
        if (anforderung.IstFreigegeben) Freigeben(anforderung);
    }

    internal void Freigeben(PersonalAnforderung anforderung)
    {
        wartend.Remove(anforderung);
        if (anforderung.Mitarbeiter is not { } person || anforderung.RueckgabeErfolgt) return;
        // Abbruch waehrend eines Weges gibt weder die Person noch ihren Zielplatz vorzeitig frei.
        if (person.Zustand == PersonalStatus.Unterwegs) return;
        anforderung.RueckgabeErfolgt = true;
        belegtePlaetze.Remove(anforderung.Arbeitsplatz!.Id);
        person.Zustand = PersonalStatus.Frei;
        person.PatientId = null;
        person.Aufgabe = null;
        person.Ziel = null;
        Einreihen(person);
        Zuweisen();
    }
}
