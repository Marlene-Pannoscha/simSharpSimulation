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
    // ROLLENWECHSEL - Virtuelle Idle-Warteschlangen, keine physischen Warteorte.
    // Dieselbe Laufzeitperson kann gleichzeitig in mehreren Listen stehen, solange sie frei ist.
    // Diese Listen sind von den wartenden Patientenaufgaben in wartend getrennt.
    private readonly Dictionary<string, LinkedList<PersonalLaufzeit>> freie = new(StringComparer.Ordinal)
    { ["Rezeption"] = new(), ["Schwester"] = new(), ["Arzt"] = new() };
    private readonly Dictionary<string, PersonalLaufzeit> personen;
    // Arbeitsplatzbelegung ist unabhaengig von der Personenliste. Reserviert wird ab
    // Zuweisung bis Aufgabenende, also auch waehrend des Personalweges.
    // Freies Personal behaelt seinen Standort, haelt aber keine Aufgabenreservierung am Platz.
    private readonly HashSet<string> belegtePlaetze = new(StringComparer.Ordinal);
    // Behandlungsraeume sind bereits waehrend des Personalweges exklusiv reserviert.
    // Mehrere Rezeptionstische im Empfang duerfen weiterhin parallel genutzt werden.
    private readonly HashSet<string> einzelraeume;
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
        einzelraeume = plan.Arbeitsplaetze.Where(p => p.Rolle is "Arzt" or "Schwester")
            .Select(p => p.RaumId).ToHashSet(StringComparer.Ordinal);
        schichtende = schichtendeMinuten;
        zufall = new Random(seed);
        // Genau ein veraenderliches Objekt je eingestellter Person und Tag;
        // die JSON-Vorlagen werden hier nicht automatisch zu weiterem Personal erweitert.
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
        plan.Arbeitsplaetze.Where(p => p.Rolle == rolle && IstArbeitsplatzFrei(p)).Select(p => p.Id).ToArray();

    private bool IstArbeitsplatzFrei(PersonalArbeitsplatz platz) =>
        !belegtePlaetze.Contains(platz.Id) &&
        (!einzelraeume.Contains(platz.RaumId) || !plan.Arbeitsplaetze.Any(p =>
            p.RaumId == platz.RaumId && belegtePlaetze.Contains(p.Id)));

    // Kompatible numerische IDs fuer die bisherigen Trace-Auswertungen; die stabile ID bleibt zusaetzlich erhalten.
    internal int PersonalNummer(string id, string rolle) =>
        Array.FindIndex(plan.Personen.Where(p => p.Qualifikationen.Contains(rolle)).ToArray(), p => p.Id == id) + 1;

    public IReadOnlyList<PersonalMomentaufnahme> ZustaendeLesen(double minute) =>
        personen.Values.Select(p => p.Lesen(minute)).ToArray();

    public bool IstVerfuegbar(string rolle) =>
        Jetzt < schichtende && FreiePersonalIds(rolle).Count > 0 && FreieArbeitsplatzIds(rolle).Count > 0;

    // Eine Patientenaufgabe anmelden und sofort pruefen, ob sie jetzt ausfuehrbar ist.
    // Es gibt keinen Grenzwert wie Wechsel erst ab drei Patienten.
    // Bereits reservierte Aufgaben werden durch neu eintreffende Aufgaben nicht unterbrochen.
    public PersonalAnforderung Anfordern(string rolle, int prioritaet = 0, int patientId = 0)
    {
        PersonalDefinition.PruefeRolle(rolle);
        var anforderung = new PersonalAnforderung(this, env, rolle, prioritaet, naechsteNummer++, patientId);
        wartend.Add(anforderung);
        Zuweisen();
        return anforderung;
    }

    // Beispiel S1 mit Schwester/Rezeption: beide Listen erhalten dieselbe Referenz.
    // Die Person wird dadurch nicht verdoppelt und laeuft physisch nirgends hin.
    private void Einreihen(PersonalLaufzeit person)
    {
        foreach (string rolle in person.Definition.Qualifikationen)
            if (plan.RollenwechselErlaubt || rolle == person.Definition.Stammrolle)
                freie[rolle].AddLast(person);
    }

    // Entscheidung 1: Welche wartende Aufgabenrolle hat Vorrang? Arzt, Schwester, Rezeption.
    // Dieser Rang ist keine Bevorzugung der Stammrolle einer einzelnen Person.
    private static int Rollenrang(string rolle) => rolle switch
    {
        "Arzt" => 0,
        "Schwester" => 1,
        "Rezeption" => 2,
        _ => throw new ArgumentException("Unbekannte Rolle: " + rolle)
    };

    // Entscheidungskette: Aufgabenrolle -> Anforderungsreihenfolge (FIFO).
    // Danach geeignete freie Person waehlen: passende Stammrolle zuerst,
    // danach weniger erlaubte Rollen und bei Gleichstand FIFO der freien Personen.
    // Nicht ausfuehrbare Aufgaben werden uebersprungen; andere passende Aufgaben koennen parallel starten.
    private void Zuweisen()
    {
        if (Jetzt >= schichtende) return;
        // Nur aktuell ausfuehrbare Aufgaben werden zugeteilt. Rollenrang gilt vor
        // FIFO entscheidet innerhalb einer Rolle.
        foreach (var anforderung in wartend.OrderBy(a => Rollenrang(a.Rolle))
            .ThenBy(a => a.Nummer).ToArray())
        {
            // Zuerst Personal mit der Stammrolle der Aufgabe. Ist niemand frei, darf
            // anderes qualifiziertes Personal aushelfen. Innerhalb beider Gruppen gilt:
            // weniger erlaubte Rollen zuerst, bei Gleichstand FIFO (stabile Sortierung).
            // Die Stammrolle ist nur eine Bevorzugung, keine feste Bindung und kein Rueckruf.
            var person = freie[anforderung.Rolle]
                .OrderBy(p => p.Definition.Stammrolle == anforderung.Rolle ? 0 : 1)
                .ThenBy(p => plan.RollenwechselErlaubt ? p.Definition.Qualifikationen.Count : 1).FirstOrDefault();
            var plaetze = plan.Arbeitsplaetze.Where(p => p.Rolle == anforderung.Rolle && IstArbeitsplatzFrei(p)).ToArray();
            if (person is null || plaetze.Length == 0) continue;
            // Arzt/Schwester bevorzugen ihren konfigurierten Startarbeitsplatz.
            // Ist dessen Raum reserviert oder die Aufgabenrolle anders, dient ein
            // anderer freier Raum als Ausweichplatz. Kein Rueckruf laufender Aufgaben.
            // Nur diese Ausweichwahl und die Rezeption nutzen den eigenen Zufallsgenerator.
            var eigenerPlatz = anforderung.Rolle is "Arzt" or "Schwester"
                ? plaetze.FirstOrDefault(p => p.Id == plan.Startplaetze[person.Id]) : null;
            var platz = eigenerPlatz ?? plaetze[zufall.Next(plaetze.Length)];
            // Sofort aus ALLEN Idle-Listen entfernen, bevor die Zuweisung gemeldet wird.
            // SimSharp verarbeitet diesen Block ohne yield; keine zweite Aufgabe kann die Person dazwischen buchen.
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
            // Einheiten: Meter / (Meter pro Sekunde) ergibt Sekunden; /60 ergibt Modellminuten.
            // Bis zur Ankunft bleibt die Person fuer alle anderen Rollen gesperrt.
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

    // Erst hier wird das Ziel zum neuen Standort. Eine Aufgabe wartet gegebenenfalls
    // anschliessend noch auf den Patienten. Ein unterwegs erfolgter Abbruch wird jetzt freigegeben.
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
        // Kein Rueckweg zur Stammrolle: Der letzte Standort bleibt erhalten.
        // Alle erlaubten Idle-Listen wieder fuellen und vorhandene wartende Aufgaben sofort pruefen.
        // So funktioniert der Wechsel auch ohne einen neu eintreffenden Patienten.
        Einreihen(person);
        Zuweisen();
    }
}
