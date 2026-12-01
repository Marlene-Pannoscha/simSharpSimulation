using System;
using System.Collections.Generic;
using System.Linq;

namespace simSharpSimulation;

/// <summary>Unveraenderliches Personenmodell mit fachlicher Qualifikationspruefung.</summary>
public sealed class PersonalDefinition
{
    private static readonly HashSet<string> Rollen = new(StringComparer.Ordinal)
        { "Rezeption", "Schwester", "Arzt" };

    public string Id { get; }
    public string Stammrolle { get; }
    public IReadOnlyList<string> Qualifikationen { get; }

    public PersonalDefinition(string id, string stammrolle, IEnumerable<string> qualifikationen)
    {
        ArgumentNullException.ThrowIfNull(qualifikationen);
        var rollen = qualifikationen.ToArray();
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Eine Personal-ID darf nicht leer sein.", nameof(id));
        if (rollen.Length == 0 || rollen.Any(r => r is null || !Rollen.Contains(r)) ||
            rollen.Distinct(StringComparer.Ordinal).Count() != rollen.Length)
            throw new ArgumentException("Qualifikationen muessen bekannte, eindeutige Rollen enthalten.", nameof(qualifikationen));
        if (!rollen.Contains(stammrolle, StringComparer.Ordinal))
            throw new ArgumentException("Die Stammrolle braucht eine passende Qualifikation.", nameof(stammrolle));
        Id = id;
        Stammrolle = stammrolle;
        Qualifikationen = Array.AsReadOnly(rollen);
    }

    internal static void PruefeRolle(string rolle)
    {
        if (rolle is null || !Rollen.Contains(rolle))
            throw new ArgumentException("Unbekannte Personalrolle: " + rolle, nameof(rolle));
    }
}
