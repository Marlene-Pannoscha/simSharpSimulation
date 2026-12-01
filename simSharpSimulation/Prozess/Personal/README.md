# Personalverwaltung im Simulationskern

Dieser Ordner trennt zwei fachlich verschiedene Personalmodelle. Beide liegen
vollstaendig im SimSharp-Kern und brauchen keine Godot-Referenz.

## Struktur und Verantwortung

| Datei | Aufgabe |
|---|---|
| [PersonalRollenPool.cs](PersonalRollenPool.cs) | Gemeinsamer Pool fuer individuelle Personen mit mehreren erlaubten Rollen. Aufgabenprioritaet, Stammrollen-Bevorzugung, Personenauswahl, Arbeitsplatzreservierung und Freigabe. |
| [PersonalLaufzeit.cs](PersonalLaufzeit.cs) | Genau ein Zustand je eingestellter Person und Tag: frei, unterwegs oder beschaeftigt; Standort, Rolle, Aufgabe und Wegposition. |
| [PersonalAnforderung.cs](PersonalAnforderung.cs) | Reservierung einer Aufgabe, getrennte Ereignisse fuer Zuweisung und Personalankunft, sichere Freigabe ueber Dispose. |
| [FesteRollen/MitarbeiterPool.cs](FesteRollen/MitarbeiterPool.cs) | Gemeinsame technische Implementierung der bisherigen rollenfesten Pools mit PriorityResource und numerischen Mitarbeiter-IDs. |
| [FesteRollen/BeweglicherArztPool.cs](FesteRollen/BeweglicherArztPool.cs) | Oeffentliche Arzt-Schnittstelle fuer den bisherigen Ablauf; delegiert an eine eigene MitarbeiterPool-Instanz. |
| [FesteRollen/BeweglicherSchwesterPool.cs](FesteRollen/BeweglicherSchwesterPool.cs) | Oeffentliche Schwester-Schnittstelle fuer den bisherigen Ablauf; delegiert an eine eigene MitarbeiterPool-Instanz. |

Die beiden Beweglicher-Pools sind fast identische Huellen. Ihre gemeinsame
Implementierung ist bereits in MitarbeiterPool gebuendelt. Sie sind jedoch nicht
identisch mit PersonalRollenPool: Getrennte rollenfeste Poolinstanzen kennen keine
gemeinsame Person mit mehreren Qualifikationen und keine rollenuebergreifende
Reservierung.

## Welcher Ablauf wird benutzt?

Mit [PersonalEinsatzplan](../../Ressourcen/PersonalEinsatzplan.cs) erzeugt der
[PatientenProzess](../PatientenProzess/PatientenProzess.cs) taeglich einen neuen
PersonalRollenPool. Die Stationsphasen leiten an
[DynamischePersonalPhase](../DynamischePersonalPhase.cs) weiter. Dieser gemeinsame
Stationsablauf bleibt neben ArztPhase, SchwesterPhase und RezeptionPhase im
uebergeordneten Prozessordner: Er organisiert die Behandlung, waehrend der Pool
Personal und Arbeitsplatz zuweist.

Ohne Einsatzplan verwenden die bisherigen Aufrufer weiterhin BeweglicherArztPool,
BeweglicherSchwesterPool und die feste Rezeptionsressource. Deshalb werden diese
Klassen weiterhin benoetigt und nicht geloescht.

Die Initialisierung erstellt gegenwaertig auch im dynamischen Betrieb noch die
bisherigen Poolobjekte; die dynamischen Stationsphasen buchen jedoch ausschliesslich
ueber den gemeinsamen PersonalRollenPool.

## Regeln im gemeinsamen Pool

1. Ausfuehrbare Aufgaben nach Arzt, Schwester, Rezeption sortieren.
2. Innerhalb einer Rolle Patientenprioritaet, danach Anforderungsreihenfolge verwenden.
3. Unter geeigneten freien Personen passende Stammrolle bevorzugen; anschliessend
   weniger erlaubte Rollen und bei Gleichstand die FIFO-Reihenfolge verwenden.
4. Person sofort aus allen passenden Idle-Warteschlangen entfernen und Arbeitsplatz reservieren.
5. Personal waehrend des Weges reserviert halten; die Phase wartet auf beide Ankuenfte.
6. Nach Aufgabenende Person und Platz freigeben, wartende Aufgaben erneut pruefen.
   Ohne Aufgabe bleibt die Person am letzten Standort.

## Technische Einbindung

Die Namespaces bleiben simSharpSimulation. Ordner dienen hier der Orientierung;
Aufrufer und Reflection behalten ihre bisherigen Typnamen und Schnittstellen.
Das Core-Projekt bindet Prozess/**/*.cs rekursiv ein. Das WPF-Projekt verwendet die
rekursive SDK-Standardeinbindung. Deshalb sind keine neuen Compile-Eintraege und
keine Aenderungen in der Godot-Anbindung notwendig.

Die Personalvorlagen und unveraenderlichen Eingabemodelle bleiben im Ressourcenordner.