using System;
using System.Collections.Generic;
using System.Linq;

namespace simSharpSimulation;

public enum PersonalStatus { Frei, Unterwegs, Beschaeftigt }

public sealed record PersonalMomentaufnahme(string Id, string Rolle, PersonalStatus Zustand,
    string StandortId, string? ZielId, int? PatientId, string? Aufgabe, double X, double Z,
    double AbfahrtMinute, double AnkunftMinute);

/// <summary>Genau ein veraenderlicher Zustand je Person und Simulationstag.</summary>
public sealed class PersonalLaufzeit
{
    public PersonalDefinition Definition { get; }
    public string Id => Definition.Id;
    public string AktuelleRolle { get; internal set; }
    public PersonalStatus Zustand { get; internal set; } = PersonalStatus.Frei;
    public PersonalArbeitsplatz Standort { get; internal set; }
    public PersonalArbeitsplatz? Ziel { get; internal set; }
    public int? PatientId { get; internal set; }
    public string? Aufgabe { get; internal set; }
    public double AbfahrtMinute { get; internal set; }
    public double AnkunftMinute { get; internal set; }
    internal IReadOnlyList<PersonalWegpunkt> Wegpunkte { get; set; } = Array.Empty<PersonalWegpunkt>();

    internal PersonalLaufzeit(PersonalDefinition definition, PersonalArbeitsplatz start)
    {
        Definition = definition;
        Standort = start;
        AktuelleRolle = start.Rolle;
    }

    public PersonalMomentaufnahme Lesen(double minute)
    {
        double x = Standort.X, z = Standort.Z;
        if (Zustand == PersonalStatus.Unterwegs && Ziel is not null)
        {
            double faktor = Math.Clamp((minute - AbfahrtMinute) / Math.Max(1e-12, AnkunftMinute - AbfahrtMinute), 0, 1);
            double laenge = 0;
            for (int i = 1; i < Wegpunkte.Count; i++)
                laenge += PersonalEinsatzplan.Abstand(Wegpunkte[i - 1], Wegpunkte[i]);
            double rest = faktor * laenge;
            for (int i = 1; i < Wegpunkte.Count; i++)
            {
                double abschnitt = PersonalEinsatzplan.Abstand(Wegpunkte[i - 1], Wegpunkte[i]);
                if (abschnitt > 0 && rest <= abschnitt)
                {
                    double t = rest / abschnitt;
                    x = Wegpunkte[i - 1].X + t * (Wegpunkte[i].X - Wegpunkte[i - 1].X);
                    z = Wegpunkte[i - 1].Z + t * (Wegpunkte[i].Z - Wegpunkte[i - 1].Z);
                    break;
                }
                rest -= abschnitt;
                x = Wegpunkte[i].X;
                z = Wegpunkte[i].Z;
            }
        }
        return new(Id, AktuelleRolle, Zustand, Standort.Id, Ziel?.Id, PatientId, Aufgabe,
            x, z, AbfahrtMinute, AnkunftMinute);
    }
}
