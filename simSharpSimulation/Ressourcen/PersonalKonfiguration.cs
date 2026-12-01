using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace simSharpSimulation;

/// <summary>Laedt und validiert die Personal- und Qualifikationsmatrix aus den Simulationsressourcen.</summary>
public sealed class PersonalKonfiguration
{
    public IReadOnlyList<PersonalDefinition> Personen { get; }
    // Die unveraenderten Metadaten (etwa Modell und Startrolle) bleiben fuer Clients erhalten.
    public string Json { get; }

    private PersonalKonfiguration(string json, IReadOnlyList<PersonalDefinition> personen)
    {
        Personen = personen;
        Json = json;
    }

    // ROLLENWECHSEL - Eine Quelle: Auch Godot liest diese Datei ueber PersonalKonfigurationBridge.
    // personal.json ist eine Vorlagenliste; erst der Einsatzplan bestimmt, wer eingestellt ist.
    // JSON-Felder: id = Identitaet, stammrolle = Personalgruppe, qualifikationen = erlaubte Aufgaben,
    // einsatzrolle = Startrolle, modell = Aussehen der Figur. Die letzten beiden bleiben im Roh-JSON.
    public static PersonalKonfiguration Laden(string? pfad = null)
    {
        pfad ??= Path.Combine(KonfigurationJsonExport.ErmittleRessourcenOrdner(), "personal.json");
        return AusJson(File.ReadAllText(pfad));
    }

    /// <summary>
    /// Liest IDs, Qualifikationen und Stammrollen. Alte Eintraege ohne Stammrolle
    /// verwenden ihre erste Qualifikation. Einsatzrolle und Modell bleiben im
    /// Original-JSON fuer Clients erhalten; sie erzeugen keine weiteren Arbeitskraefte.
    /// </summary>
    public static PersonalKonfiguration AusJson(string json)
    {
        using var dokument = JsonDocument.Parse(json);
        var wurzel = dokument.RootElement;
        if (wurzel.ValueKind != JsonValueKind.Object ||
            !wurzel.TryGetProperty("personal", out var personal) ||
            personal.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("personal.json braucht eine Personenliste.", nameof(json));
        if (wurzel.TryGetProperty("schema_version", out var version) &&
            (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int nummer) || nummer != 1))
            throw new ArgumentException("Unbekannte Personalkonfigurationsversion.", nameof(json));

        // Jeden Eintrag fachlich pruefen und danach doppelte IDs verhindern:
        // Dieselbe ID darf niemals versehentlich zwei unabhaengige Laufzeitpersonen erzeugen.
        var personen = personal.EnumerateArray().Select(LesePerson).ToArray();
        if (personen.Length == 0 || personen.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != personen.Length)
            throw new ArgumentException("Die Personenliste ist leer oder enthaelt doppelte IDs.", nameof(json));
        return new PersonalKonfiguration(json, Array.AsReadOnly(personen));
    }

    // Alte Eintraege ohne Stammrolle verwenden die erste Qualifikation;
    // neue Eintraege koennen die Stammrolle ausdruecklich angeben.
    private static PersonalDefinition LesePerson(JsonElement eintrag)
    {
        if (eintrag.ValueKind != JsonValueKind.Object ||
            !eintrag.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
            !eintrag.TryGetProperty("qualifikationen", out var qualifikationen) ||
            qualifikationen.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("Ungueltiger Personaleintrag.");

        var rollen = qualifikationen.EnumerateArray().Select(LeseQualifikation).ToArray();
        string stammrolle = rollen.FirstOrDefault() ?? "";
        if (eintrag.TryGetProperty("stammrolle", out var stamm))
        {
            if (stamm.ValueKind != JsonValueKind.String)
                throw new ArgumentException("Eine Stammrolle muss ein Rollenname sein.");
            stammrolle = stamm.GetString()!;
        }
        return new PersonalDefinition(id.GetString()!, stammrolle, rollen);
    }

    private static string LeseQualifikation(JsonElement rolle)
    {
        if (rolle.ValueKind != JsonValueKind.String)
            throw new ArgumentException("Eine Qualifikation muss ein Rollenname sein.");
        return rolle.GetString()!;
    }
}
