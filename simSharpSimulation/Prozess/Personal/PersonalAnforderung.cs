using System;
using SimSharp;

namespace simSharpSimulation;

/// <summary>Atomare Reservierung einer Person und eines Arbeitsplatzes bis zur Freigabe.</summary>
public sealed class PersonalAnforderung : IDisposable
{
    private readonly PersonalRollenPool pool;
    // ROLLENWECHSEL - Zwei getrennte Ereignisse: Ereignis bedeutet, dass Personal und
    // Arbeitsplatz zugeteilt sind; Ankunft bedeutet, dass der Personalweg abgeschlossen ist.
    // Die Behandlung darf nicht schon beim ersten dieser Ereignisse beginnen.
    public Event Ereignis { get; }
    public Event Ankunft { get; }
    public string Rolle { get; }
    public PersonalDefinition? Person => Mitarbeiter?.Definition;
    public PersonalLaufzeit? Mitarbeiter { get; internal set; }
    public PersonalArbeitsplatz? Arbeitsplatz { get; internal set; }
    public bool IstFreigegeben { get; private set; }
    public int PatientId { get; }
    internal bool RueckgabeErfolgt { get; set; }
    // Prioritaet bleibt fuer bestehende Aufrufer erhalten, beeinflusst die Zuteilung aber nicht.
    // Nummer ist die fortlaufende Anforderungsreihenfolge (FIFO innerhalb einer Rolle).
    internal int Prioritaet { get; }
    internal long Nummer { get; }

    internal PersonalAnforderung(PersonalRollenPool pool, Simulation env, string rolle, int prioritaet, long nummer, int patientId)
    {
        this.pool = pool;
        Ereignis = new Event(env);
        Ankunft = new Event(env);
        Rolle = rolle;
        Prioritaet = prioritaet;
        Nummer = nummer;
        PatientId = patientId;
    }

    // using gibt die Reservierung auch bei Abbruch zurueck. Mehrfaches Dispose ist harmlos.
    // Laeuft die Person noch, merkt sich der Pool den Abbruch und gibt sie erst bei Ankunft frei.
    public void Dispose()
    {
        if (IstFreigegeben) return;
        IstFreigegeben = true;
        pool.Freigeben(this);
    }
}
