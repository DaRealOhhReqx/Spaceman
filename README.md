# Spaceman

Festplatten-Analyse-Tool für Windows (C# / .NET 8 / WPF) – nur lesend, schnell, für lokale Laufwerke, Netzlaufwerke und UNC-Pfade.

## Status: Phase 1

| Funktion | Stand |
|---|---|
| Scan lokal / Netzlaufwerk / UNC (`\\server\freigabe`), parallel, abbrechbar (Teilergebnis bleibt erhalten) | ✅ |
| Ordnerbaum mit Größe und Prozentanteil | ✅ |
| Treemap (Squarified), Klick = markieren, Doppelklick = Ordner öffnen, Farben nach Dateityp | ✅ |
| Fehlerliste (Ordner ohne Zugriff) | ✅ |
| Scan speichern/laden (SQLite) | ✅ |
| CSV-Export (UTF-8 mit BOM, Trennzeichen je nach Sprache) | ✅ |
| Oberfläche Deutsch / Englisch | ✅ |
| Größte / alte Dateien, Dateitypen, Alter, Besitzer | Phase 2/3 |
| Duplikate finden und automatisch bereinigen | Phase 4 |
| Excel- und PDF-Export, MFT-Schnellmodus, Adminmodus, Installer | Phase 5 |

### Bekannte Einschränkungen (Phase 1)
- Es wird die logische Dateigröße gezählt, nicht die „Größe auf Datenträger“.
- Hardlinks werden noch mehrfach gezählt.
- Symlinks/Junctions werden nicht verfolgt, Cloud-Platzhalter (OneDrive, nicht heruntergeladen) zählen als 0 Byte.
- Der gesamte Baum liegt im Arbeitsspeicher (grob 150–250 Byte pro Datei). Für sehr große Scans (zig Millionen Dateien) wird das später auf Streaming in die Datenbank umgestellt.

## Programm herunterladen

Jeder Push startet den Workflow **build** (GitHub → Actions). Dort unter *Artifacts* → `Spaceman-win-x64` die `Spaceman.exe` herunterladen (eigenständig, keine .NET-Installation nötig).

## Selbst bauen

```bash
dotnet test tests/Spaceman.Core.Tests
dotnet publish src/Spaceman.Wpf -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## Aufbau

- `src/Spaceman.Core` – Scanner, Baum-Modell, Treemap-Layout, CSV-Export, SQLite-Speicher (plattformunabhängig, getestet)
- `src/Spaceman.Wpf` – Oberfläche (WPF)
- `tests/Spaceman.Core.Tests` – Unit-Tests
