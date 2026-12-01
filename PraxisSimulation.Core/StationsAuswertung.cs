namespace PraxisSimulation.Core;

internal readonly record struct Stationsereignis(double Minute, string Typ, int PatientId);
internal readonly record struct Bestandspunkt(double Minute, int Anzahl);
internal sealed record Dauerstatistik(int Anzahl, double Mittelwert, double Maximum)
{
    internal static Dauerstatistik Berechnen(IReadOnlyCollection<double> dauern) =>
        dauern.Count == 0 ? new(0, 0, 0) : new(dauern.Count, dauern.Average(), dauern.Max());
}
internal sealed record Bestandsreihe(IReadOnlyList<Bestandspunkt> Punkte, int Maximum, double Mittelbestand,
    IReadOnlyList<double> Dauern, Dauerstatistik Statistik, int Offen);
internal sealed record Stationsergebnis(Bestandsreihe Warten, Bestandsreihe Bedienung,
    IReadOnlyList<double> BisBeginn, Dauerstatistik WartezeitBisBeginn);
internal sealed record Stationsbericht(double Dauer, double Oeffnungsdauer, double Nachlauf,
    IReadOnlyDictionary<string, Stationsergebnis> Stationen);

internal static class StationsAuswertung
{
    private enum Aktion { Wartebeginn, Direktzugang, Warteende, Abbruch, Bedienbeginn, Bedienende }

    private static readonly Dictionary<string, (string Station, Aktion Aktion)> Regeln = new()
    {
        ["betritt_rezeption_warteschlange"] = ("Rezeption", Aktion.Wartebeginn),
        ["betritt_rezeption"] = ("Rezeption", Aktion.Warteende),
        ["startet_rezeption"] = ("Rezeption", Aktion.Bedienbeginn),
        ["beendet_rezeption"] = ("Rezeption", Aktion.Bedienende),
        ["bricht_ab_wegen_feierabend_rezeption"] = ("Rezeption", Aktion.Abbruch),
        ["betritt_wartezimmer_schwester"] = ("Schwester", Aktion.Wartebeginn),
        ["schwester_frei"] = ("Schwester", Aktion.Direktzugang),
        ["betritt_schwester_warteschlange"] = ("Schwester", Aktion.Wartebeginn),
        ["verlaesst_wartezimmer_schwester"] = ("Schwester", Aktion.Warteende),
        ["betritt_schwesterzimmer"] = ("Schwester", Aktion.Warteende),
        ["startet_schwester_prozess"] = ("Schwester", Aktion.Bedienbeginn),
        ["beendet_schwester_prozess"] = ("Schwester", Aktion.Bedienende),
        ["bricht_ab_wegen_feierabend_schwester"] = ("Schwester", Aktion.Abbruch),
        ["betritt_wartezimmer_fuer_arzt"] = ("Arzt", Aktion.Wartebeginn),
        ["verlaesst_wartezimmer_fuer_arzt"] = ("Arzt", Aktion.Warteende),
        ["betritt_arztzimmer"] = ("Arzt", Aktion.Warteende),
        ["startet_arzt_behandlung"] = ("Arzt", Aktion.Bedienbeginn),
        ["beendet_arzt_behandlung"] = ("Arzt", Aktion.Bedienende),
        ["bricht_ab_wegen_feierabend_arzt"] = ("Arzt", Aktion.Abbruch)
    };

    internal static Stationsbericht Berechnen(IEnumerable<Stationsereignis> ereignisse, double ende, double oeffnungsdauer)
    {
        var lauf = new Lauf();
        foreach (var ev in ereignisse) lauf.Erfassen(ev);
        return lauf.Abschliessen(ende, oeffnungsdauer);
    }

    internal sealed class Lauf
    {
        private readonly Dictionary<string, Station> stationen = new()
        {
            ["Rezeption"] = new(), ["Schwester"] = new(), ["Arzt"] = new()
        };
        private readonly HashSet<int> inPraxis = new();
        private double minute;

        internal (int InPraxis, int Wartend, int InBedienung) Belegung() =>
            (inPraxis.Count, stationen.Values.Sum(s => s.Wartend), stationen.Values.Sum(s => s.InBedienung));

        internal void Erfassen(Stationsereignis ev)
        {
            if (ev.PatientId <= 0) return;
            // Die Reihenfolge bei gleicher Modellzeit entspricht dem SimSharp-Ereignisstrom.
            minute = Math.Max(minute, ev.Minute);
            if (ev.Typ == "betritt_klinik") inPraxis.Add(ev.PatientId);
            if (ev.Typ == "verlaesst_klinik") inPraxis.Remove(ev.PatientId);
            if (ev.Typ is "geht_zum_ausgang" or "verlaesst_klinik")
            {
                foreach (var station in stationen.Values)
                    station.Verarbeite(Aktion.Abbruch, ev.PatientId, minute);
            }
            else if (Regeln.TryGetValue(ev.Typ, out var regel))
            {
                stationen[regel.Station].Verarbeite(regel.Aktion, ev.PatientId, minute);
            }
        }

        internal Stationsbericht Abschliessen(double ende, double oeffnungsdauer)
        {
            ende = Math.Max(ende, minute);
            return new Stationsbericht(ende, oeffnungsdauer, Math.Max(0, ende - oeffnungsdauer),
                stationen.ToDictionary(p => p.Key, p => p.Value.Abschliessen(ende)));
        }
    }

    private sealed class Station
    {
        private readonly Zeitreihe warten = new();
        private readonly Zeitreihe bedienung = new();
        private readonly Dictionary<int, double> ankuenfte = new();
        private readonly List<double> bisBeginn = new();

        internal int Wartend => warten.Anzahl;
        internal int InBedienung => bedienung.Anzahl;

        internal void Verarbeite(Aktion aktion, int id, double minute)
        {
            switch (aktion)
            {
                case Aktion.Wartebeginn:
                    ankuenfte.TryAdd(id, minute);
                    warten.Beginnen(id, minute);
                    break;
                case Aktion.Direktzugang:
                    ankuenfte.TryAdd(id, minute);
                    break;
                case Aktion.Abbruch:
                    ankuenfte.Remove(id);
                    warten.Beenden(id, minute);
                    break;
                case Aktion.Warteende:
                    warten.Beenden(id, minute);
                    break;
                case Aktion.Bedienbeginn:
                    warten.Beenden(id, minute);
                    if (ankuenfte.Remove(id, out double ankunft)) bisBeginn.Add(minute - ankunft);
                    bedienung.Beginnen(id, minute);
                    break;
                case Aktion.Bedienende:
                    bedienung.Beenden(id, minute);
                    break;
            }
        }

        internal Stationsergebnis Abschliessen(double ende) =>
            new(warten.Abschliessen(ende), bedienung.Abschliessen(ende), bisBeginn, Dauerstatistik.Berechnen(bisBeginn));
    }

    private sealed class Zeitreihe
    {
        private readonly Dictionary<int, double> offen = new();
        private readonly List<Bestandspunkt> punkte = [new(0, 0)];
        private readonly List<double> dauern = new();
        private double personenminuten;
        private int maximum;

        internal int Anzahl => offen.Count;

        internal void Beginnen(int id, double minute)
        {
            if (offen.TryAdd(id, minute)) ErfasseBestand(minute);
        }

        internal void Beenden(int id, double minute)
        {
            if (!offen.Remove(id, out double beginn)) return;
            dauern.Add(minute - beginn);
            ErfasseBestand(minute);
        }

        private void ErfasseBestand(double minute)
        {
            var vorher = punkte[^1];
            var aktuell = new Bestandspunkt(minute, offen.Count);
            if (minute == vorher.Minute)
            {
                punkte[^1] = aktuell;
                return;
            }
            personenminuten += (minute - vorher.Minute) * vorher.Anzahl;
            maximum = Math.Max(maximum, vorher.Anzahl);
            punkte.Add(aktuell);
        }

        internal Bestandsreihe Abschliessen(double ende)
        {
            ErfasseBestand(ende);
            return new Bestandsreihe(punkte, Math.Max(maximum, offen.Count),
                ende > 0 ? personenminuten / ende : 0, dauern, Dauerstatistik.Berechnen(dauern), offen.Count);
        }
    }
}
