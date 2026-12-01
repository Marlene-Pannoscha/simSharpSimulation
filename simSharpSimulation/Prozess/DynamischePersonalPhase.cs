using System;
using System.Collections.Generic;
using SimSharp;
using static simSharpSimulation.SimulationsHelfer;

namespace simSharpSimulation;

/// <summary>Gemeinsamer Offline-Ablauf mit atomarer Personal-/Platzreservierung.</summary>
public static class DynamischePersonalPhase
{
    public static IEnumerable<Event> Durchlaufe(Simulation env, int patientId, string rolle,
        PersonalRollenPool pool, PatientenTyp patientenTyp, double ankunftszeit, bool hatTermin,
        TimeSpan patientenweg, TimeSpan wegZumAusgang, double behandlungsdauer,
        SimulationsDaten daten, BehandlungsPhaseErgebnis ergebnis, PrognoseRessourcenStatus prognose,
        bool behandlungBereitsFertig = false, bool direktZurSchwester = false)
    {
        double schichtende = SimulationKonfiguration.SIMULATIONSDAUER;
        bool warFrei = pool.IstVerfuegbar(rolle);
        bool wartetSchwester = rolle == "Schwester" && (!direktZurSchwester || !warFrei);
        double Jetzt() => AktuelleSimulationszeitMinuten(env);
        if (rolle == "Rezeption")
        {
            daten.LogEvent(Jetzt(), "betritt_rezeption_warteschlange", patientId);
            daten.LogEvent(Jetzt(), warFrei ? "rezeption_frei" : "rezeption_nicht_frei", patientId);
            if (!warFrei) daten.LogEvent(Jetzt(), "wartet_in_rezeption_warteschlange", patientId);
        }
        if (wartetSchwester) daten.LogEvent(Jetzt(), "betritt_schwester_warteschlange", patientId);
        int prioritaet = rolle == "Rezeption" ? 0 : ErmittlePatientenPrioritaet(patientenTyp);
        prognose.RegistriereWartend(patientId, behandlungsdauer, prioritaet);
        bool abgebrochen = Jetzt() >= schichtende;
        if (!abgebrochen)
        {
            using var auftrag = pool.Anfordern(rolle, prioritaet, patientId);
            var schluss = env.Timeout(TimeSpan.FromMinutes(Math.Max(0, schichtende - Jetzt())));
            yield return auftrag.Ereignis | schluss;
            abgebrochen = !auftrag.Ereignis.IsProcessed || Jetzt() >= schichtende;
            if (!abgebrochen)
            {
                var platz = auftrag.Arbeitsplatz!;
                int personalNummer = pool.PersonalNummer(auftrag.Person!.Id, rolle);
                void Log(string typ, double dauer = 0) => daten.LogEvent(Jetzt(), typ, patientId,
                    arztId: rolle == "Arzt" ? personalNummer : null,
                    schwesterId: rolle == "Schwester" ? personalNummer : null,
                    bewegungsdauerMinuten: dauer, personalId: auftrag.Person!.Id,
                    arbeitsplatzId: platz.Id, personalRolle: rolle);
                if (rolle == "Arzt") Log("verlaesst_wartezimmer_fuer_arzt");
                if (wartetSchwester) Log("verlaesst_wartezimmer_schwester");
                if (rolle == "Rezeption" && !warFrei) Log("rezeption_frei");
                string geht = rolle switch { "Rezeption" => "geht_zum_rezeptionsplatz", "Schwester" => "geht_zur_schwester", _ => "geht_zum_arzt" };
                Log(geht, patientenweg.TotalMinutes);
                var patientAnkunft = env.Timeout(patientenweg);
                yield return (patientAnkunft & auftrag.Ankunft) | schluss;
                abgebrochen = !patientAnkunft.IsProcessed || !auftrag.Ankunft.IsProcessed || Jetzt() >= schichtende;
                if (!abgebrochen)
                {
                    Log(rolle switch { "Rezeption" => "betritt_rezeption", "Schwester" => "betritt_schwesterzimmer", _ => "betritt_arztzimmer" });
                    string startet = rolle switch { "Rezeption" => "startet_rezeption", "Schwester" => "startet_schwester_prozess", _ => "startet_arzt_behandlung" };
                    string beendet = rolle switch { "Rezeption" => "beendet_rezeption", "Schwester" => "beendet_schwester_prozess", _ => "beendet_arzt_behandlung" };
                    if (rolle == "Rezeption") Log(behandlungBereitsFertig ? "behandlung_bereits_fertig" : "behandlung_nicht_fertig");
                    if (rolle == "Arzt") daten.ErfasseArztBehandlungBegonnen(env.StartDate);
                    Log(startet);
                    prognose.StarteBehandlung(patientId, Jetzt(), behandlungsdauer);
                    double warten = Jetzt() - ankunftszeit;
                    switch (rolle)
                    {
                        case "Rezeption":
                            daten.ErfasseRezeptionWartezeit(warten, hatTermin);
                            daten.ErfasseRezeptionBehandlungszeit(behandlungsdauer, hatTermin);
                            break;
                        case "Schwester":
                            daten.ErfasseSchwesterWartezeit(warten, patientenTyp, hatTermin);
                            daten.ErfasseSchwesterBehandlungszeit(behandlungsdauer, hatTermin, patientenTyp);
                            break;
                        case "Arzt":
                            daten.ErfasseArztWartezeit(warten, hatTermin, patientenTyp);
                            daten.ErfasseArztBehandlungszeit(behandlungsdauer, hatTermin, patientenTyp);
                            break;
                    }
                    // Bereits begonnene Behandlungen werden nach Feierabend abgeschlossen.
                    yield return env.Timeout(TimeSpan.FromMinutes(behandlungsdauer));
                    Log(beendet);
                    prognose.BeendeBehandlung(patientId);
                    if (rolle == "Rezeption")
                        Log(behandlungBereitsFertig ? "macht_folgetermin_aus_oder_rezept" :
                            hatTermin ? "rezeption_hat_termin" : "rezeption_ohne_termin");
                }
            }
        }
        if (!abgebrochen) yield break;
        prognose.EntfernePatient(patientId);
        string rolleKlein = rolle.ToLowerInvariant();
        switch (rolle)
        {
            case "Rezeption": daten.ErfasseRezeptionAbbruchFeierabend(env.StartDate); break;
            case "Schwester": daten.ErfasseSchwesterAbbruchFeierabend(env.StartDate); break;
            case "Arzt": daten.ErfasseArztAbbruchFeierabend(env.StartDate); break;
        }
        daten.LogEvent(Jetzt(), "bricht_ab_wegen_feierabend_" + rolleKlein, patientId);
        daten.LogEvent(Jetzt(), "geht_zum_ausgang", patientId, bewegungsdauerMinuten: wegZumAusgang.TotalMinutes);
        yield return env.Timeout(wegZumAusgang);
        daten.LogEvent(Jetzt(), "verlaesst_klinik", patientId);
        daten.SchliessePrognosen(patientId, Jetzt());
        ergebnis.MarkiereKlinikVerlassen();
    }
}
