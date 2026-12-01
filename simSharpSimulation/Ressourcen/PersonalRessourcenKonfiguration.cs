namespace simSharpSimulation;

// Gemeinsame Kapazitaeten und Servicezeiten der drei Personalrollen.
// KonfigurationJsonExport.LadeAlle() setzt die Werte aus den jeweiligen JSON-Dateien.
// Die Klassennamen bleiben fuer Simulation, WPF, Diagramme und Godot-Anbindung erhalten.

/// <summary>Kapazitaet und mittlere Behandlungsdauer der Aerzte.</summary>
// ROLLENWECHSEL - Diese bisherigen Zahlen bleiben fuer Standardbesetzung, alte
// Aufrufer und Prognosen bestehen. Sie ersetzen keine Liste individueller Personen.
// Im neuen Offlinebetrieb entscheidet der gemeinsame Rollenpool ueber die wirkliche Verfuegbarkeit.
public static class ArztKonfiguration
{
    public static int ANZAHL_AERZTE { get; set; }
    public static double MITTLERE_BEHANDLUNGSDAUER { get; set; }
}

/// <summary>Kapazitaet und mittlere Behandlungsdauer der Schwestern.</summary>
public static class SchwesterKonfiguration
{
    public static int ANZAHL_SCHWESTERN { get; set; }
    public static double MITTLERE_BEHANDLUNGSDAUER { get; set; }
}

/// <summary>Kapazitaet und Servicezeitparameter der Rezeption.</summary>
public static class RezeptionKonfiguration
{
    public static int ANZAHL_REZEPTIONISTEN { get; set; }
    public static double MITTELREZEPTIONSZEIT { get; set; }
    public static double VARIATIONSKOEFFIZIENT_REZEPTION { get; set; }
}
