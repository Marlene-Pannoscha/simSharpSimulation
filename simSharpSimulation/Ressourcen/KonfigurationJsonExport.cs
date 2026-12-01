using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace simSharpSimulation
{
    internal static class KonfigurationJsonExport
    {
        private static readonly JsonSerializerOptions JsonOptionen = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static FinanzKonfigurationJson Finanzen { get; private set; } = new();
        public static IReadOnlyList<PersonalDefinition> Personal { get; private set; } = Array.Empty<PersonalDefinition>();

        // Hilfszugang: berechnete Mietkosten pro Tag auf Basis der Raumflaechen.
        public static double MietkostenProTag => Finanzen.Fixkosten.BerechneMietkostenProTag();

        public static void LadeAlle()
        {
            string zielOrdner = ErmittleRessourcenOrdner();
            if (!AlleKonfigurationsdateienVorhanden(zielOrdner))
            {
                throw new FileNotFoundException($"Konfigurationen fehlen im Ressourcenordner: {zielOrdner}");
            }

            // ROLLENWECHSEL - Vorlagen gemeinsam mit den uebrigen Ressourcen laden und pruefen.
            // Die folgenden Anzahl-Werte bestimmen weiterhin die Standardbesetzung (1/1/2),
            // nicht die Summe aller in der Personal-JSON vorhandenen Vorlagen.
            var personal = PersonalKonfiguration.Laden(Path.Combine(zielOrdner, "personal.json"));
            var arzt = LeseJson<ArztKonfigurationJson>(Path.Combine(zielOrdner, "arzt-konfiguration.json"));
            ArztKonfiguration.ANZAHL_AERZTE = arzt.AnzahlAerzte;
            ArztKonfiguration.MITTLERE_BEHANDLUNGSDAUER = arzt.MittlereBehandlungsdauer;

            var schwester = LeseJson<SchwesterKonfigurationJson>(Path.Combine(zielOrdner, "schwester-konfiguration.json"));
            SchwesterKonfiguration.ANZAHL_SCHWESTERN = schwester.AnzahlSchwestern;
            SchwesterKonfiguration.MITTLERE_BEHANDLUNGSDAUER = schwester.MittlereBehandlungsdauer;

            var rezeption = LeseJson<RezeptionKonfigurationJson>(Path.Combine(zielOrdner, "rezeption-konfiguration.json"));
            RezeptionKonfiguration.ANZAHL_REZEPTIONISTEN = rezeption.AnzahlRezeptionisten;
            RezeptionKonfiguration.MITTELREZEPTIONSZEIT = rezeption.MittelRezeptionszeit;
            RezeptionKonfiguration.VARIATIONSKOEFFIZIENT_REZEPTION = rezeption.VariationskoeffizientRezeption;

            var patienten = LeseJson<PatientenKonfigurationJson>(Path.Combine(zielOrdner, "patienten-konfiguration.json"));
            PatientenKonfiguration.ZWISCHENANKUNFT_ERSTE_2_STUNDEN_MINUTEN = patienten.ZwischenankunftErste2StundenMinuten;
            PatientenKonfiguration.ZWISCHENANKUNFT_NAECHSTE_3_STUNDEN_MINUTEN = patienten.ZwischenankunftNaechste3StundenMinuten;
            PatientenKonfiguration.ZWISCHENANKUNFT_LETZTE_3_STUNDEN_MINUTEN = patienten.ZwischenankunftLetzte3StundenMinuten;
            PatientenKonfiguration.TERMIN_WAHRSCHEINLICHKEIT = patienten.TerminWahrscheinlichkeit;
            PatientenKonfiguration.TERMIN_VORBEREITUNG_WAHRSCHEINLICHKEIT = patienten.TerminVorbereitungWahrscheinlichkeit;
            PatientenKonfiguration.OHNE_TERMIN_VORBEREITUNG_WAHRSCHEINLICHKEIT = patienten.OhneTerminVorbereitungWahrscheinlichkeit;
            PatientenKonfiguration.MITTLERE_WARTEZIMMER_DAUER_SCHWESTER = patienten.MittlereWartezimmerDauerSchwester;
            PatientenKonfiguration.MITTLERE_WARTEZIMMER_DAUER_ARZT = patienten.MittlereWartezimmerDauerArzt;
            PatientenKonfiguration.MIT_TERMIN_WARTEZIMMER_FAKTOR_SCHWESTER = patienten.MitTerminWartezimmerFaktorSchwester;
            PatientenKonfiguration.OHNE_TERMIN_WARTEZIMMER_FAKTOR_SCHWESTER = patienten.OhneTerminWartezimmerFaktorSchwester;
            PatientenKonfiguration.MIT_TERMIN_WARTEZIMMER_FAKTOR_ARZT = patienten.MitTerminWartezimmerFaktorArzt;
            PatientenKonfiguration.OHNE_TERMIN_WARTEZIMMER_FAKTOR_ARZT = patienten.OhneTerminWartezimmerFaktorArzt;
            PatientenKonfiguration.TYPEN_VERTEILUNG = patienten.TypenVerteilung
                .Select(t => (t.Typ, t.Wahrscheinlichkeit, t.BehandlungszeitArzt, t.VariationskoeffizientArzt, t.BehandlungszeitSchwester, t.VariationskoeffizientSchwester))
                .ToArray();

            var simulation = LeseJson<SimulationKonfigurationJson>(Path.Combine(zielOrdner, "simulation-konfiguration.json"));
            SimulationKonfiguration.RANDOM_SEED = simulation.RandomSeed;
            SimulationKonfiguration.SIMULATIONSDAUER = simulation.Simulationsdauer;
            SimulationKonfiguration.BEWEGUNGSZEIT_EINGANG_ZUR_REZEPTION_SEKUNDEN = simulation.BewegungszeitEingangZurRezeptionSekunden;
            SimulationKonfiguration.BEWEGUNGSZEIT_INNERHALB_KLINIK_SEKUNDEN = simulation.BewegungszeitInnerhalbKlinikSekunden;
            SimulationKonfiguration.BEWEGUNGSZEIT_ARZT_ZUM_AUSGANG_SEKUNDEN = simulation.BewegungszeitArztZumAusgangSekunden;
            SimulationKonfiguration.BEWEGUNGSZEIT_REZEPTION_ZUM_AUSGANG_SEKUNDEN = simulation.BewegungszeitRezeptionZumAusgangSekunden;

            LadeFinanzen();
            // Erst nach erfolgreichem Laden die geprueften Vorlagen fuer die Anwendung bereitstellen.
            Personal = personal.Personen;
        }

        public static void LadeFinanzen()
        {
            string zielOrdner = ErmittleRessourcenOrdner();
            if (!AlleKonfigurationsdateienVorhanden(zielOrdner))
            {
                throw new FileNotFoundException($"Konfigurationen fehlen im Ressourcenordner: {zielOrdner}");
            }

            Finanzen = LeseJson<FinanzKonfigurationJson>(Path.Combine(zielOrdner, "finanz-konfiguration.json"));
        }

        public static void ExportiereAlle()
        {
            throw new InvalidOperationException("ExportiereAlle ist deaktiviert. Bitte JSON-Konfigurationen bereitstellen.");
        }

        private static T LeseJson<T>(string pfad)
        {
            string json = File.ReadAllText(pfad);
            return JsonSerializer.Deserialize<T>(json, JsonOptionen)
                ?? throw new InvalidDataException($"Konfiguration konnte nicht geladen werden: {pfad}");
        }

        private static void SchreibeJson<T>(string pfad, T objekt)
        {
            string json = JsonSerializer.Serialize(objekt, JsonOptionen);
            File.WriteAllText(pfad, json);
        }

        private static bool AlleKonfigurationsdateienVorhanden(string ordner)
        {
            return File.Exists(Path.Combine(ordner, "arzt-konfiguration.json"))
                && File.Exists(Path.Combine(ordner, "schwester-konfiguration.json"))
                && File.Exists(Path.Combine(ordner, "rezeption-konfiguration.json"))
                && File.Exists(Path.Combine(ordner, "patienten-konfiguration.json"))
                && File.Exists(Path.Combine(ordner, "simulation-konfiguration.json"))
                && File.Exists(Path.Combine(ordner, "finanz-konfiguration.json"))
                && File.Exists(Path.Combine(ordner, "personal.json"));
        }

        internal static string ErmittleRessourcenOrdner()
        {
            string ausgabeRessourcen = Path.Combine(AppContext.BaseDirectory, "Ressourcen");
            if (Directory.Exists(ausgabeRessourcen))
                return ausgabeRessourcen;

            string aktuellerOrdner = Directory.GetCurrentDirectory();
            string projektRessourcen = Path.Combine(aktuellerOrdner, "simSharpSimulation", "Ressourcen");
            if (Directory.Exists(projektRessourcen))
            {
                return projektRessourcen;
            }

            return Path.Combine(aktuellerOrdner, "Ressourcen");
        }
    }

    internal sealed class ArztKonfigurationJson
    {
        public int AnzahlAerzte { get; set; }
        public double MittlereBehandlungsdauer { get; set; }
        public string Beschreibung { get; set; } = string.Empty;
    }

    internal sealed class SchwesterKonfigurationJson
    {
        public int AnzahlSchwestern { get; set; }
        public double MittlereBehandlungsdauer { get; set; }
        public string Beschreibung { get; set; } = string.Empty;
    }

    internal sealed class RezeptionKonfigurationJson
    {
        public int AnzahlRezeptionisten { get; set; }
        public double MittelRezeptionszeit { get; set; }
        public double VariationskoeffizientRezeption { get; set; } = 1.0;
        public string Beschreibung { get; set; } = string.Empty;
    }

    internal sealed class PatientenKonfigurationJson
    {
        public double ZwischenankunftErste2StundenMinuten { get; set; }
        public double ZwischenankunftNaechste3StundenMinuten { get; set; }
        public double ZwischenankunftLetzte3StundenMinuten { get; set; }
        public double TerminWahrscheinlichkeit { get; set; }
        public double TerminVorbereitungWahrscheinlichkeit { get; set; }
        public double OhneTerminVorbereitungWahrscheinlichkeit { get; set; }
        public double MittlereWartezimmerDauerSchwester { get; set; }
        public double MittlereWartezimmerDauerArzt { get; set; }
        public double MitTerminWartezimmerFaktorSchwester { get; set; }
        public double OhneTerminWartezimmerFaktorSchwester { get; set; }
        public double MitTerminWartezimmerFaktorArzt { get; set; }
        public double OhneTerminWartezimmerFaktorArzt { get; set; }
        public List<PatientenTypKonfigurationJson> TypenVerteilung { get; set; } = new();
        public string Beschreibung { get; set; } = string.Empty;
    }

    internal sealed class PatientenTypKonfigurationJson
    {
        public PatientenTyp Typ { get; set; }
        public double Wahrscheinlichkeit { get; set; }
        public double BehandlungszeitArzt { get; set; }
        public double VariationskoeffizientArzt { get; set; }
        public double BehandlungszeitSchwester { get; set; }
        public double VariationskoeffizientSchwester { get; set; }
    }

    internal sealed class SimulationKonfigurationJson
    {
        public int RandomSeed { get; set; }
        public double Simulationsdauer { get; set; }
        public int BewegungszeitEingangZurRezeptionSekunden { get; set; }
        public int BewegungszeitInnerhalbKlinikSekunden { get; set; }
        public int BewegungszeitArztZumAusgangSekunden { get; set; }
        public int BewegungszeitRezeptionZumAusgangSekunden { get; set; }
    }

    internal sealed class FinanzKonfigurationJson
    {
        public PersonalKostenJson Personal { get; set; } = new();
        public FixkostenJson Fixkosten { get; set; } = new();
        public VariableKostenJson VariableKosten { get; set; } = new();
        public VersicherungsKostenJson Versicherung { get; set; } = new();
        public SaisonfaktorenJson Saisonfaktoren { get; set; } = new();
    }

    internal sealed class PersonalKostenJson
    {
        public double ArztLohnProPatient { get; set; } = 30.0;
        public double ArztLohnProStunde { get; set; } = 85.0;
        public double SchwesterLohnProStunde { get; set; } = 32.0;
        public double RezeptionLohnProStunde { get; set; } = 24.0;
        public int ArbeitsstundenProTag { get; set; } = 8;
    }

    internal sealed class FixkostenJson
    {
        public List<MietkostenMietAufteilung> MietkostenAufteilung { get; set; } = new();
        public int AnzahlBehandlungsraeumeSchwester { get; set; }
        public double FlaecheBehandlungsraumSchwesterQuadratmeter { get; set; }
        public int AnzahlBehandlungsraeumeArzt { get; set; }
        public double FlaecheBehandlungsraumArztQuadratmeter { get; set; }
        public double FlaecheWartezimmerQuadratmeter { get; set; }
        public double InfrastrukturProTag { get; set; }
        public double ITUndVerwaltungProTag { get; set; }
        public double VersicherungenProTag { get; set; }
        public double EnergiekostenProQmProMonat { get; set; }
        public double ReinigungskostenProQmProMonat { get; set; }
        // JSON uses 'GeraeteLeasingProTag' (no hyphen/umlaut) — map to this property name.
        public double GeraeteLeasingProTag { get; set; }
        public double GeraeteWartungProTag { get; set; }
        public double SonstigeFixkostenProTag { get; set; }

        public double BerechneMietkostenProTag()
        {
            double flaecheGesamt = (AnzahlBehandlungsraeumeSchwester * FlaecheBehandlungsraumSchwesterQuadratmeter)
                + (AnzahlBehandlungsraeumeArzt * FlaecheBehandlungsraumArztQuadratmeter)
                + FlaecheWartezimmerQuadratmeter;

            // Bestimme geeigneten Preis pro Quadratmeter aus der Aufteilung.
            var aufteilung = MietkostenAufteilung?.FirstOrDefault(s => flaecheGesamt >= s.MinFlaeche && flaecheGesamt <= s.MaxFlaeche);
            double kostenProQm = aufteilung?.KostenProQm ?? MietkostenAufteilung?.LastOrDefault()?.KostenProQm ?? 0.0;
            return (kostenProQm * Math.Max(flaecheGesamt, 0.0) * 12.0) / 365.0;
        }
    }

    internal sealed class VariableKostenJson
    {
        public double MedizinischesMaterialProPatient { get; set; } = 13.85;
    }

    internal sealed class MietkostenMietAufteilung
    {
        public double MinFlaeche { get; set; }
        public double MaxFlaeche { get; set; }
        public double KostenProQm { get; set; }
    }

    internal sealed class VersicherungsKostenJson
    {
        public double AnteilPrivatversichert { get; set; } = 0.2;
        public double EinnahmePrivatpatient { get; set; } = 150.0;
        public double EinnahmeGesetzlichPatient { get; set; } = 90.0;
    }

    internal sealed class SaisonfaktorenJson
    {
        public double Winter { get; set; }
        public double Fruehling { get; set; }
        public double Sommer { get; set; }
        public double Herbst { get; set; }
    }
}
