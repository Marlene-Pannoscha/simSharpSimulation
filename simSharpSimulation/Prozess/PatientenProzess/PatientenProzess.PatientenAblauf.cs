using System;
using System.Collections.Generic;
using SimSharp;
using static simSharpSimulation.SimulationsHelfer;

namespace simSharpSimulation
{
    // Diese Datei enthält den fachlichen End-to-End-Ablauf eines einzelnen Patienten.
    // Hier werden die Stationsphasen in der richtigen Reihenfolge zusammengesetzt.
    internal sealed partial class PatientenProzess
    {
        /*Schritt P4: Der Weg des Patienten
        Beschreibt exakt, was passiert, von der Tür bis zur Entlassung.
        Prozesslogik eines einzelnen Patienten in der Klinik.
        /// Ablauf: Ankunft -> Rezeption -> (Wartezimmer) -> Schwester -> Arzt -> Abgang
        Hinweis zum Realitätsmodell:
        - Schwester/Arzt nutzen gemeinsame Pools und priorisieren nach Patientenbedarf.
        - Terminpatienten warten im Schnitt kürzer über kürzere Wartezimmerdauer.
        - Patienten ohne Termin warten im Schnitt länger, laufen aber parallel weiter.
        */
        // ROLLENWECHSEL - Der Patient durchlaeuft weiterhin dieselben fachlichen Stationen.
        // Alle vier Stationsaufrufe (auch die zweite Rezeption) erhalten denselben Personalpool.
        // Die Phasen fordern eine Aufgabe an; hier wird keine Person von Hand auf eine andere Rolle gesetzt.
        private IEnumerable<Event> Patient(
            Simulation env,
            int patientId,
            Resource rezeption,
            BeweglicherSchwesterPool schwestern,
            BeweglicherArztPool aerzte,
            Resource arztzimmer,
            Resource schwesterzimmer)
        {
            TimeSpan eingangZurRezeptionDauer = TimeSpan.FromSeconds(SimulationKonfiguration.BEWEGUNGSZEIT_EINGANG_ZUR_REZEPTION_SEKUNDEN);
            TimeSpan interneBewegungsdauer = TimeSpan.FromSeconds(SimulationKonfiguration.BEWEGUNGSZEIT_INNERHALB_KLINIK_SEKUNDEN);
            TimeSpan arztZumAusgangDauer = TimeSpan.FromSeconds(SimulationKonfiguration.BEWEGUNGSZEIT_ARZT_ZUM_AUSGANG_SEKUNDEN);
            TimeSpan rezeptionZumAusgangDauer = TimeSpan.FromSeconds(SimulationKonfiguration.BEWEGUNGSZEIT_REZEPTION_ZUM_AUSGANG_SEKUNDEN);

            // Phase P-B: Individueller Patientenablauf.
            // Schritt P4.1: Aktuelle Simulationszeit in Minuten holen.
            double jetztMinuten = AktuelleSimulationszeitMinuten(env);

            // Schritt P4.2: Patient betritt die Klinik (Startpunkt des individuellen Ablaufs).
            // EREIGNIS 1: Patient betritt die Klinik
            daten.LogEvent(jetztMinuten, "betritt_klinik", patientId);

            // Schritt P4.3: Ankunftszeit merken (Basis für Wartezeit-Berechnungen).
            double ankunftszeit = jetztMinuten;
            daten.EchteAnkunftszeiten.Add(ankunftszeit);

            // Schritt P4.3B: Patienten-Typ zuweisen basierend auf Verteilung.
            PatientenTyp patientenTyp = PatientenKonfiguration.WaehlePatientenTyp(rnd);
            daten.ErfassePatientenTyp(patientenTyp);

            // Schritt P4.3A: Terminstatus früh festlegen, damit die Rezeption ihn kennt und loggen kann.
            bool hatTermin = rnd.NextDouble() < PatientenKonfiguration.TERMIN_WAHRSCHEINLICHKEIT;
            // Dauern und Pfadentscheidungen werden einmal vorab gezogen, auch fuer spaeter nicht genutzte Stationen.
            // Prognose und Ablauf verwenden dieselben Werte; die Ziehungsreihenfolge muss erhalten bleiben.
            double ersteRezeptionsdauer = ZieheRezeptionsdauer(rnd);
            double zweiteRezeptionsdauer = ZieheRezeptionsdauer(rnd);
            double schwesterBehandlungsdauer = ZieheSchwesterBehandlungsdauer(patientenTyp, rnd);
            double arztBehandlungsdauer = ZieheArztBehandlungsdauer(patientenTyp, rnd);
            double schwesterWartezimmerdauer = ZieheSchwesterWartezimmerdauer(hatTermin, rnd);
            double arztWartezimmerdauer = ZieheArztWartezimmerdauer(hatTermin, rnd);
            double vorbereitungsWahrscheinlichkeit = hatTermin
                ? PatientenKonfiguration.TERMIN_VORBEREITUNG_WAHRSCHEINLICHKEIT
                : PatientenKonfiguration.OHNE_TERMIN_VORBEREITUNG_WAHRSCHEINLICHKEIT;
            bool brauchtVorbereitung = rnd.NextDouble() < vorbereitungsWahrscheinlichkeit;
            bool gehtNachArztZurRezeption = rnd.NextDouble() < WahrscheinlichkeitNachArztZurRezeption;
            // Bearbeitungszeit umfasst nur Stationsleistungen; die Gesamtprognose enthaelt zusaetzlich Wege und Warten.
            double prognoseBearbeitungsRestzeitAbAnkunft =
                ersteRezeptionsdauer +
                (brauchtVorbereitung ? schwesterBehandlungsdauer : 0.0) +
                arztBehandlungsdauer +
                (gehtNachArztZurRezeption ? zweiteRezeptionsdauer : 0.0);
            PlaneRezeptionsAnkunft(
                env,
                patientId,
                eingangZurRezeptionDauer.TotalMinutes,
                ersteRezeptionsdauer);
            double erwarteteRestzeitAbAnkunft =
                eingangZurRezeptionDauer.TotalMinutes +
                SchaetzeRezeptionsQueueWartezeit(env, patientId, ersteRezeptionsdauer, eingangZurRezeptionDauer.TotalMinutes) +
                ersteRezeptionsdauer +
                (brauchtVorbereitung
                    ? ((2.0 * interneBewegungsdauer.TotalMinutes) + schwesterWartezimmerdauer + schwesterBehandlungsdauer)
                    : 0.0) +
                (brauchtVorbereitung ? SchaetzeSchwesterQueueWartezeit(
                    env,
                    patientId,
                    schwesterBehandlungsdauer,
                    patientenTyp,
                    eingangZurRezeptionDauer.TotalMinutes + ersteRezeptionsdauer + interneBewegungsdauer.TotalMinutes + schwesterWartezimmerdauer) : 0.0) +
                BerechneRestzeitAbSchwester(interneBewegungsdauer, arztBehandlungsdauer, arztWartezimmerdauer) +
                SchaetzeArztQueueWartezeit(
                    env,
                    patientId,
                    arztBehandlungsdauer,
                    patientenTyp,
                    eingangZurRezeptionDauer.TotalMinutes +
                    ersteRezeptionsdauer +
                    (brauchtVorbereitung ? ((2.0 * interneBewegungsdauer.TotalMinutes) + schwesterWartezimmerdauer + schwesterBehandlungsdauer) : 0.0) +
                    interneBewegungsdauer.TotalMinutes +
                    arztWartezimmerdauer) +
                (gehtNachArztZurRezeption ? SchaetzeRezeptionsQueueWartezeit(env, patientId, zweiteRezeptionsdauer) : 0.0) +
                BerechneRestzeitNachArztMitKonkretemPfad(
                    gehtNachArztZurRezeption,
                    interneBewegungsdauer,
                    rezeptionZumAusgangDauer,
                    arztZumAusgangDauer,
                    zweiteRezeptionsdauer);

            if (!DarfPatientNachAufnahmeprognoseNochRein(env, patientId))
            {
                foreach (var ev in WeiseWegenAufnahmeprognoseAb(env, patientId, TimeSpan.Zero))
                    yield return ev;
                yield break;
            }

            if (!ErfassePrognoseCheckpoint(
                env,
                patientId,
                "Ankunft",
                erwarteteRestzeitAbAnkunft,
                prognoseBearbeitungsRestzeitAbAnkunft,
                0.0))
            {
                foreach (var ev in BrichWegenPrognoseAb(env, patientId, "Ankunft", TimeSpan.Zero))
                    yield return ev;
                yield break;
            }

            // Schritt P4.4: Rezeption durchlaufen.
            // --- REZEPTION (RECEPTION) PHASE ---
            daten.LogEvent(AktuelleSimulationszeitMinuten(env), "geht_zur_rezeption", patientId, bewegungsdauerMinuten: eingangZurRezeptionDauer.TotalMinutes);
            yield return env.Timeout(eingangZurRezeptionDauer);
            double ankunftszeitRezeption = AktuelleSimulationszeitMinuten(env);

            var ersteRezeptionErgebnis = new BehandlungsPhaseErgebnis();
            foreach (var ev in RezeptionPhase.DurchlaufeRezeption(
                env, patientId, rezeption, ankunftszeitRezeption, hatTermin,
                behandlungBereitsFertig: false,
                wegZumAusgang: rezeptionZumAusgangDauer,
                behandlungsdauer: ersteRezeptionsdauer,
                daten: daten, ergebnis: ersteRezeptionErgebnis, prognoseStatus: rezeptionStatus, personalpool: Personalpool))
                yield return ev;

            if (ersteRezeptionErgebnis.PatientHatKlinikVerlassen)
            {
                EntferneAktivePatientenPrognose(patientId);
                yield break;
            }

            // Terminstatus und Vorbereitungsbedarf bestimmen die protokollierten Entscheidungen.
            bool direktZurSchwester = ErmittleDirektenSchwesterZugang(
                env, patientId, hatTermin, brauchtVorbereitung, schwestern);

            // Schritt P4.10: Falls Schwester nicht übersprungen wird,
            // Schwester-Phase (Variante mit Prüfung) durchlaufen.
            double prognoseBearbeitungsRestzeitNachRezeption =
                (brauchtVorbereitung ? schwesterBehandlungsdauer : 0.0) +
                arztBehandlungsdauer +
                (gehtNachArztZurRezeption ? zweiteRezeptionsdauer : 0.0);
            double prognoseBearbeitungsRestzeitVorSchwester =
                schwesterBehandlungsdauer +
                arztBehandlungsdauer +
                (gehtNachArztZurRezeption ? zweiteRezeptionsdauer : 0.0);
            double prognoseBearbeitungsRestzeitNachSchwester =
                arztBehandlungsdauer +
                (gehtNachArztZurRezeption ? zweiteRezeptionsdauer : 0.0);
            double verbrauchteBearbeitungszeitNachRezeption = ersteRezeptionsdauer;
            double verbrauchteBearbeitungszeitNachSchwester =
                ersteRezeptionsdauer +
                (brauchtVorbereitung ? schwesterBehandlungsdauer : 0.0);

            if (brauchtVorbereitung)
            {
                PlaneSchwesterAnkunft(
                    env,
                    patientId,
                    direktZurSchwester ? 0.0 : interneBewegungsdauer.TotalMinutes + schwesterWartezimmerdauer,
                    schwesterBehandlungsdauer,
                    patientenTyp);
            }
            else
            {
                PlaneArztAnkunft(
                    env,
                    patientId,
                    interneBewegungsdauer.TotalMinutes + arztWartezimmerdauer,
                    arztBehandlungsdauer,
                    patientenTyp);
            }

            if (IstDurchAufnahmeprognoseAbgewiesen(env, patientId))
            {
                foreach (var ev in WeiseWegenAufnahmeprognoseAb(env, patientId, rezeptionZumAusgangDauer))
                    yield return ev;
                yield break;
            }

            if (!ErfassePrognoseCheckpoint(
                env,
                patientId,
                "NachRezeption",
                BerechneSchwesterRestzeitNachRezeption(
                    brauchtVorbereitung,
                    direktZurSchwester,
                    interneBewegungsdauer,
                    schwesterBehandlungsdauer,
                    schwesterWartezimmerdauer) +
                (brauchtVorbereitung ? SchaetzeSchwesterQueueWartezeit(
                    env,
                    patientId,
                    schwesterBehandlungsdauer,
                    patientenTyp,
                    direktZurSchwester ? 0.0 : interneBewegungsdauer.TotalMinutes + schwesterWartezimmerdauer) : 0.0) +
                BerechneRestzeitAbSchwester(interneBewegungsdauer, arztBehandlungsdauer, arztWartezimmerdauer) +
                SchaetzeArztQueueWartezeit(
                    env,
                    patientId,
                    arztBehandlungsdauer,
                    patientenTyp,
                    brauchtVorbereitung
                        ? ((direktZurSchwester ? 0.0 : interneBewegungsdauer.TotalMinutes + schwesterWartezimmerdauer) +
                           schwesterBehandlungsdauer +
                           interneBewegungsdauer.TotalMinutes +
                           arztWartezimmerdauer)
                        : interneBewegungsdauer.TotalMinutes + arztWartezimmerdauer) +
                (gehtNachArztZurRezeption ? SchaetzeRezeptionsQueueWartezeit(env, patientId, zweiteRezeptionsdauer) : 0.0) +
                BerechneRestzeitNachArztMitKonkretemPfad(
                    gehtNachArztZurRezeption,
                    interneBewegungsdauer,
                    rezeptionZumAusgangDauer,
                    arztZumAusgangDauer,
                    zweiteRezeptionsdauer),
                prognoseBearbeitungsRestzeitNachRezeption,
                verbrauchteBearbeitungszeitNachRezeption))
            {
                foreach (var ev in BrichWegenPrognoseAb(env, patientId, "NachRezeption", rezeptionZumAusgangDauer))
                    yield return ev;
                yield break;
            }

            if (brauchtVorbereitung)
            {
                double ankunftszeitSchwesterWartebereich = AktuelleSimulationszeitMinuten(env);
                if (!direktZurSchwester)
                {
                    daten.LogEvent(AktuelleSimulationszeitMinuten(env), "geht_ins_wartezimmer_schwester", patientId, bewegungsdauerMinuten: interneBewegungsdauer.TotalMinutes);
                    yield return env.Timeout(interneBewegungsdauer);
                    ankunftszeitSchwesterWartebereich = AktuelleSimulationszeitMinuten(env);
                    daten.LogEvent(ankunftszeitSchwesterWartebereich, "betritt_wartezimmer_schwester", patientId);
                    yield return env.Timeout(TimeSpan.FromMinutes(schwesterWartezimmerdauer));
                }

                if (!ErfassePrognoseCheckpoint(
                    env,
                    patientId,
                    "VorSchwester",
                    interneBewegungsdauer.TotalMinutes +
                    schwesterBehandlungsdauer +
                    SchaetzeSchwesterQueueWartezeit(env, patientId, schwesterBehandlungsdauer, patientenTyp) +
                    BerechneRestzeitAbSchwester(interneBewegungsdauer, arztBehandlungsdauer, arztWartezimmerdauer) +
                    SchaetzeArztQueueWartezeit(
                        env,
                        patientId,
                        arztBehandlungsdauer,
                        patientenTyp,
                        schwesterBehandlungsdauer + interneBewegungsdauer.TotalMinutes + arztWartezimmerdauer) +
                    (gehtNachArztZurRezeption ? SchaetzeRezeptionsQueueWartezeit(env, patientId, zweiteRezeptionsdauer) : 0.0) +
                    BerechneRestzeitNachArztMitKonkretemPfad(
                        gehtNachArztZurRezeption,
                        interneBewegungsdauer,
                        rezeptionZumAusgangDauer,
                        arztZumAusgangDauer,
                        zweiteRezeptionsdauer),
                    prognoseBearbeitungsRestzeitVorSchwester,
                    verbrauchteBearbeitungszeitNachRezeption))
                {
                    foreach (var ev in BrichWegenPrognoseAb(env, patientId, "VorSchwester", interneBewegungsdauer))
                        yield return ev;
                    yield break;
                }

                var schwesterErgebnis = new BehandlungsPhaseErgebnis();
                // --- SCHWESTER (NURSE) PHASE ---
                foreach (var ev in SchwesterPhase.DurchlaufeSchwester(
                    env,
                    patientId,
                    schwestern,
                    patientenTyp,
                    ankunftszeitSchwesterWartebereich,
                    hatTermin,
                    direktZurSchwester,
                    interneBewegungsdauer,
                    schwesterBehandlungsdauer,
                    schwesterzimmer,
                    daten,
                    schwesterErgebnis,
                    schwesterStatus, Personalpool))
                    yield return ev;

                if (schwesterErgebnis.PatientHatKlinikVerlassen)
                {
                    EntferneAktivePatientenPrognose(patientId);
                    yield break;
                }

                if (IstDurchAufnahmeprognoseAbgewiesen(env, patientId))
                {
                    foreach (var ev in WeiseWegenAufnahmeprognoseAb(env, patientId, interneBewegungsdauer))
                        yield return ev;
                    yield break;
                }

                PlaneArztAnkunft(
                    env,
                    patientId,
                    interneBewegungsdauer.TotalMinutes + arztWartezimmerdauer,
                    arztBehandlungsdauer,
                    patientenTyp);

                if (!ErfassePrognoseCheckpoint(
                    env,
                    patientId,
                    "NachSchwester",
                    BerechneRestzeitAbSchwester(interneBewegungsdauer, arztBehandlungsdauer, arztWartezimmerdauer) +
                    SchaetzeArztQueueWartezeit(
                        env,
                        patientId,
                        arztBehandlungsdauer,
                        patientenTyp,
                        interneBewegungsdauer.TotalMinutes + arztWartezimmerdauer) +
                    (gehtNachArztZurRezeption ? SchaetzeRezeptionsQueueWartezeit(env, patientId, zweiteRezeptionsdauer) : 0.0) +
                    BerechneRestzeitNachArztMitKonkretemPfad(
                        gehtNachArztZurRezeption,
                        interneBewegungsdauer,
                        rezeptionZumAusgangDauer,
                        arztZumAusgangDauer,
                        zweiteRezeptionsdauer),
                    prognoseBearbeitungsRestzeitNachSchwester,
                    verbrauchteBearbeitungszeitNachSchwester))
                {
                    foreach (var ev in BrichWegenPrognoseAb(env, patientId, "NachSchwester", interneBewegungsdauer))
                        yield return ev;
                    yield break;
                }
            }
            else
            {
                // Ohne Vorbereitungsbedarf wird die Schwesterphase uebersprungen.
                daten.LogEvent(AktuelleSimulationszeitMinuten(env), "ueberspringt_schwester", patientId);
            }

            // Schritt P4.11: Wartevorgang für den Arzt.
            // Alle Patienten (mit/ohne Termin, mit/ohne Schwester) kommen hier an, bevor sie zum Arzt gehen.
            daten.LogEvent(AktuelleSimulationszeitMinuten(env), "geht_ins_wartezimmer_fuer_arzt", patientId, bewegungsdauerMinuten: interneBewegungsdauer.TotalMinutes);

            // Der Weg ins Arzt-Wartezimmer ist ebenfalls eine interne Bewegung.
            yield return env.Timeout(interneBewegungsdauer);
            double ankunftszeitArztWartebereich = AktuelleSimulationszeitMinuten(env);
            daten.LogEvent(ankunftszeitArztWartebereich, "betritt_wartezimmer_fuer_arzt", patientId);

            yield return env.Timeout(TimeSpan.FromMinutes(arztWartezimmerdauer));

            if (IstDurchAufnahmeprognoseAbgewiesen(env, patientId))
            {
                foreach (var ev in WeiseWegenAufnahmeprognoseAb(env, patientId, interneBewegungsdauer))
                    yield return ev;
                yield break;
            }

            if (!ErfassePrognoseCheckpoint(
                env,
                patientId,
                "VorArzt",
                interneBewegungsdauer.TotalMinutes +
                arztBehandlungsdauer +
                SchaetzeArztQueueWartezeit(env, patientId, arztBehandlungsdauer, patientenTyp) +
                (gehtNachArztZurRezeption ? SchaetzeRezeptionsQueueWartezeit(env, patientId, zweiteRezeptionsdauer) : 0.0) +
                BerechneRestzeitNachArztMitKonkretemPfad(
                    gehtNachArztZurRezeption,
                    interneBewegungsdauer,
                    rezeptionZumAusgangDauer,
                    arztZumAusgangDauer,
                    zweiteRezeptionsdauer),
                prognoseBearbeitungsRestzeitNachSchwester,
                verbrauchteBearbeitungszeitNachSchwester))
            {
                foreach (var ev in BrichWegenPrognoseAb(env, patientId, "VorArzt", interneBewegungsdauer))
                    yield return ev;
                yield break;
            }

            // Schritt P4.12: Arzt-Phase durchlaufen.
            // --- ARZT (DOCTOR) PHASE ---
            var arztErgebnis = new BehandlungsPhaseErgebnis();
            foreach (var ev in ArztPhase.DurchlaufeArzt(
                env,
                patientId,
                aerzte,
                patientenTyp,
                ankunftszeitArztWartebereich,
                hatTermin,
                interneBewegungsdauer,
                arztBehandlungsdauer,
                arztzimmer,
                daten,
                arztErgebnis,
                arztStatus, Personalpool))
                yield return ev;

            if (arztErgebnis.PatientHatKlinikVerlassen)
            {
                EntferneAktivePatientenPrognose(patientId);
                yield break;
            }

            if (IstDurchAufnahmeprognoseAbgewiesen(env, patientId))
            {
                foreach (var ev in WeiseWegenAufnahmeprognoseAb(env, patientId, arztZumAusgangDauer))
                    yield return ev;
                yield break;
            }

            // Schritt P4.13: Nach dem Arzt entscheidet sich, ob der Patient noch einmal zur Rezeption muss.
            double prognoseBearbeitungsRestzeitNachArzt =
                gehtNachArztZurRezeption ? zweiteRezeptionsdauer : 0.0;
            double verbrauchteBearbeitungszeitNachArzt =
                verbrauchteBearbeitungszeitNachSchwester +
                arztBehandlungsdauer;
            if (gehtNachArztZurRezeption)
            {
                PlaneRezeptionsAnkunft(
                    env,
                    patientId,
                    interneBewegungsdauer.TotalMinutes,
                    zweiteRezeptionsdauer);
            }

            if (!ErfassePrognoseCheckpoint(
                env,
                patientId,
                "NachArzt",
                BerechneRestzeitNachArztMitKonkretemPfad(
                    gehtNachArztZurRezeption,
                    interneBewegungsdauer,
                    rezeptionZumAusgangDauer,
                    arztZumAusgangDauer,
                    zweiteRezeptionsdauer) +
                (gehtNachArztZurRezeption ? SchaetzeRezeptionsQueueWartezeit(env, patientId, zweiteRezeptionsdauer, interneBewegungsdauer.TotalMinutes) : 0.0),
                prognoseBearbeitungsRestzeitNachArzt,
                verbrauchteBearbeitungszeitNachArzt))
            {
                foreach (var ev in BrichWegenPrognoseAb(env, patientId, "NachArzt", arztZumAusgangDauer))
                    yield return ev;
                yield break;
            }
            jetztMinuten = AktuelleSimulationszeitMinuten(env);
            daten.LogEvent(jetztMinuten, gehtNachArztZurRezeption ? "geht_nach_arzt_zur_rezeption" : "verlaesst_nach_arzt_ohne_rezeption", patientId,
                bewegungsdauerMinuten: gehtNachArztZurRezeption ? interneBewegungsdauer.TotalMinutes : arztZumAusgangDauer.TotalMinutes);

            if (gehtNachArztZurRezeption)
            {
                yield return env.Timeout(interneBewegungsdauer);
                jetztMinuten = AktuelleSimulationszeitMinuten(env);
                var zweiteRezeptionErgebnis = new BehandlungsPhaseErgebnis();
                foreach (var ev in RezeptionPhase.DurchlaufeRezeption(
                    env, patientId, rezeption, jetztMinuten, hatTermin,
                    behandlungBereitsFertig: true,
                    wegZumAusgang: rezeptionZumAusgangDauer,
                    behandlungsdauer: zweiteRezeptionsdauer,
                    daten: daten, ergebnis: zweiteRezeptionErgebnis, prognoseStatus: rezeptionStatus, personalpool: Personalpool))
                    yield return ev;

                if (zweiteRezeptionErgebnis.PatientHatKlinikVerlassen)
                {
                    EntferneAktivePatientenPrognose(patientId);
                    yield break;
                }

                daten.LogEvent(AktuelleSimulationszeitMinuten(env), "geht_zum_ausgang", patientId, bewegungsdauerMinuten: rezeptionZumAusgangDauer.TotalMinutes);
                yield return env.Timeout(rezeptionZumAusgangDauer);
            }
            else
            {
                daten.LogEvent(AktuelleSimulationszeitMinuten(env), "geht_zum_ausgang", patientId, bewegungsdauerMinuten: arztZumAusgangDauer.TotalMinutes);
                yield return env.Timeout(arztZumAusgangDauer);
            }

            // Schritt P4.14: Patient verlässt die Klinik (Ende des Patientenablaufs).
            // EREIGNIS 10: Patient verlässt die Klinik
            jetztMinuten = AktuelleSimulationszeitMinuten(env);
            daten.LogEvent(jetztMinuten, "verlaesst_klinik", patientId);

            // Gesamtprozesszeit = von Klinik-Eintritt bis Klinik-Austritt.
            double gesamtprozesszeit = jetztMinuten - ankunftszeit;
            daten.ErfasseGesamtprozesszeit(gesamtprozesszeit, hatTermin);
            daten.SchliessePrognosen(patientId, jetztMinuten, prognoseBearbeitungsRestzeitAbAnkunft);
            EntferneAktivePatientenPrognose(patientId);
        }

        private bool ErmittleDirektenSchwesterZugang(
            Simulation env,
            int patientId,
            bool hatTermin,
            bool brauchtVorbereitung,
            BeweglicherSchwesterPool schwestern)
        {
            daten.LogEvent(AktuelleSimulationszeitMinuten(env), hatTermin ? "hat_termin" : "hat_keinen_termin", patientId);
            if (!brauchtVorbereitung)
            {
                daten.LogEvent(AktuelleSimulationszeitMinuten(env), "keine_schwester_vorbereitung", patientId);
                return false;
            }

            daten.LogEvent(AktuelleSimulationszeitMinuten(env), "benoetigt_schwester_vorbereitung", patientId);
            // Im gemeinsamen Betrieb bedeutet frei: passende Person UND Arbeitsplatz verfuegbar.
            // Das ist nur eine momentane Abfrage, keine Reservierung. Die verbindliche Zuteilung folgt in der Phase.
            bool direktZurSchwester = Personalpool?.IstVerfuegbar("Schwester") ?? schwestern.IstFrei;
            daten.LogEvent(AktuelleSimulationszeitMinuten(env), direktZurSchwester ? "schwester_frei" : "schwester_nicht_frei", patientId);
            return direktZurSchwester;
        }
    }
}
