using System;
using SimSharp;

namespace simSharpSimulation;

/// <summary>Atomare Reservierung einer Person und eines Arbeitsplatzes bis zur Freigabe.</summary>
public sealed class PersonalAnforderung : IDisposable
{
    private readonly PersonalRollenPool pool;
    public Event Ereignis { get; }
    public Event Ankunft { get; }
    public string Rolle { get; }
    public PersonalDefinition? Person => Mitarbeiter?.Definition;
    public PersonalLaufzeit? Mitarbeiter { get; internal set; }
    public PersonalArbeitsplatz? Arbeitsplatz { get; internal set; }
    public bool IstFreigegeben { get; private set; }
    public int PatientId { get; }
    internal bool RueckgabeErfolgt { get; set; }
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

    public void Dispose()
    {
        if (IstFreigegeben) return;
        IstFreigegeben = true;
        pool.Freigeben(this);
    }
}
