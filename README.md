# Spaceman

Festplatten-Analyse-Tool für Windows (C# / .NET 8 / WPF): zeigt, wo der Platz geblieben ist, findet Duplikate und räumt sie auf. Für lokale Laufwerke, Netzlaufwerke und UNC-Pfade. Oberfläche auf Deutsch, umschaltbar auf Englisch.

## Funktionen

| Bereich | Stand |
|---|---|
| **Scan** lokal / Netzlaufwerk / UNC (`\\server\freigabe`), parallel, abbrechbar (Teilergebnis bleibt), Fehlerliste für nicht lesbare Ordner | ✅ |
| **Ordnerbaum** mit Größe und Anteil, **Treemap** (Klick = markieren, Doppelklick = Ordner öffnen) | ✅ |
| **Auswertungen**: größte Dateien, alte Dateien, Dateitypen, Altersverteilung, Besitzer – mit Filtern (Umfang, Größe, Typ, Besitzer, Suche, Datumsbasis) | ✅ |
| Treemap einfärbbar nach **Dateityp / Alter / Besitzer** | ✅ |
| **Netzwerk**: Wiederholung bei Verbindungsabbrüchen, Anmeldung mit anderen Zugangsdaten, Freigaben eines Servers auflisten | ✅ |
| **Duplikate** finden (Größe → Anfang/Ende → Prüfsumme, Hard Links zählen nicht) und **bereinigen** | ✅ |
| Scan speichern/laden (SQLite), CSV-Export des Baums und jeder Liste | ✅ |
| **Bericht als Excel oder PDF** („Bericht (Excel/PDF)…“): Zusammenfassung, Treemap-Bild, Ordner, größte/alte Dateien, Dateitypen, Alter, Besitzer, Duplikate – mit dem Umfang und den Filtern der Auswertungs-Tabs | ✅ |
| **Schnell-Scan (MFT)** für lokale NTFS-Laufwerke: liest die Dateitabelle direkt, in Sekunden statt Minuten | ✅ |
| **Installer** (`Spaceman-Setup-….exe`): ohne Administratorrechte, Startmenü-Eintrag, optional Desktop-Symbol, Deinstallation über „Apps & Features“ | ✅ |
| **Klares Weltraum-Design**: Indigo-Schwarz mit Nebel und Planetenrand, Glas-Panels, eine Akzentfarbe, Astronaut mit Besen als Symbol | ✅ |
| **Der Spaceman auf der Speicherkarte**: fegt gelöschte Dateien mit dem Besen weg, scannt mit Radar, weicht der Maus aus | ✅ |

### Schnell-Scan (MFT)
- Nur mit **Administratorrechten** („Als Administrator neu starten“), nur für **lokale NTFS-Laufwerke** und nicht zusammen mit „Besitzer erfassen“. Sonst läuft automatisch der normale Scan; die Statuszeile nennt den Grund.
- Das Ergebnis ist derselbe Baum wie beim normalen Scan (der Build vergleicht beide auf einem echten NTFS-Laufwerk).
- Bei einem ganzen Laufwerk sind auch Dateien enthalten, die der normale Scan nicht lesen darf (z. B. `System Volume Information`), die Summe kann daher größer sein.
- Gelesen wird, was bereits auf dem Laufwerk steht: Änderungen von vor wenigen Sekunden können fehlen oder alte Größen zeigen.

### Einzelne Dateien löschen
- Rechtsklick auf eine Datei im Baum, in der Treemap oder in den Listen (größte/alte Dateien, Duplikate): **„In den Papierkorb verschieben…“** oder **„Endgültig löschen…“**. In den Listen lassen sich mit Strg/Umschalt mehrere Dateien markieren.
- Tastatur in Baum und Listen: **Entf** = in den Papierkorb, **Umschalt+Entf** = endgültig löschen (beides mit Rückfrage).
- Vorher kommt immer eine Rückfrage mit Pfad und Größe; Dateien in Systembereichen (Windows, Programme, ProgramData) bekommen eine zusätzliche Warnung.
- Auf Netzlaufwerken gibt es keinen Papierkorb: dort geht nur „Endgültig löschen…“. Ordner werden nicht gelöscht.
- Danach werden Baum, Größen, Listen und die Duplikat-Gruppen aktualisiert, und es wird ein Protokoll geschrieben (`%LocalAppData%\Spaceman\logs`).

### Berichte
- **Excel:** ein Blatt „Zusammenfassung“ (mit Treemap-Bild) und je ein Blatt pro Tabelle. Größen, Prozente und Daten sind echte Zahlen (sortier- und filterbar), die Kopfzeile ist fixiert, Anteile haben Balken.
- **PDF:** Zusammenfassung, Treemap-Bild und die ersten 60 Zeilen jeder Tabelle; die vollständigen Listen stehen in der Excel-Datei.
- Das Dateiformat wählst du im Speichern-Dialog über den Dateityp.
- Bibliotheken: ClosedXML (MIT) für Excel, QuestPDF für PDF (Community-Lizenz: kostenlos für Einzelpersonen und kleine Firmen).

### Duplikate bereinigen – Sicherheit zuerst
- Die Tabelle zeigt **immer die Vorschau**: pro Gruppe „Behalten“ / „Löschen“. Erst „Bereinigen…“ mit Bestätigung löscht etwas.
- Wählbar, welche Kopie bleibt: älteste, neueste, kürzester Pfad oder eine Kopie in einem bestimmten Ordner.
- **Pro Gruppe bleibt immer mindestens eine Kopie.** Geschützte Ordner (Windows, Program Files, ProgramData) und Systemdateien werden nie gelöscht.
- Vor jedem Löschen wird die Datei **Byte für Byte mit der behaltenen Kopie verglichen**; hat sie sich seit dem Scan verändert, wird sie übersprungen.
- Standard ist der **Papierkorb**. Auf Netzlaufwerken gibt es keinen Papierkorb: dort wird nur gelöscht, wenn „Endgültig löschen“ gewählt ist (zweite Rückfrage).
- Über jede Bereinigung wird ein **Protokoll (CSV)** geschrieben: `%LocalAppData%\Spaceman\logs`.
- Für manche Dateien sind Administratorrechte nötig: „Als Administrator neu starten“ in der Werkzeugleiste. (Dann sind verbundene Netzlaufwerke wie `Z:` nicht sichtbar, UNC-Pfade schon.)

### Design
- Klar und ruhig, aber kosmisch: Indigo-Schwarz mit zwei leichten Nebeln, feinen Sternen, dem **Mond** oben rechts (scheint durch die Glas-Kopfzeile) und dem dunklen Rand eines Planeten unten rechts. Nur ein bisschen Mondstaub treibt langsam durchs Bild.
- **Kopfzeile in einer Zeile** statt einer Wand aus Schaltflächen: Logo, Pfad, Durchsuchen, Netzwerk (Freigaben, Anmelden), **Scannen** mit Scan-Optionen (Besitzer erfassen, Schnell-Scan) und Abbrechen während des Scans; alles andere in zwei Menüs: **Datei** (Scan speichern/laden, CSV-Export, Bericht) und **Einstellungen** (Sprache, Als Administrator neu starten).
- Glas-Panels mit feinem Lichtrand und kleiner Überschrift mit Planeten-Punkt; eine Akzentfarbe (Indigo); Schaltflächen mit dezentem Umriss, nur die Hauptaktion ist ausgefüllt.
- Speicherkarte: Kacheln in harmonischen, gedämpften Farben mit ganz leichter Schattierung und klaren Fugen.
- Das Symbol (`tools/make-icon.py` zeichnet es und schreibt `Spaceman.ico` und `Assets/Logo.png`): ein Astronaut, der mit einem Besen den Mondstaub wegfegt.
- Bedienelemente kommen von ModernWpfUI (MIT-Lizenz) in einer dunklen Palette; Farben, Panels und Schaltflächen stehen in `src/Spaceman.Wpf/Themes/Space.xaml`.

### Der Spaceman auf der Speicherkarte
- Gezeichnet mit weißem Helm, tiefblauem Visier (darin spiegelt sich der Mond), Antenne mit Indigo-Licht, weißen Handschuhen mit Indigo-Manschetten und Strohbesen.
- Solange nichts gescannt ist, steht er auf der Mondoberfläche und fegt ein bisschen Mondstaub.
- Er schwebt in einer Ecke der Speicherkarte und fliegt in die andere Ecke, wenn die Maus ihm zu nahe kommt; ab und zu fegt er ein bisschen.
- Beim Scannen fliegt er mit dezenten Radarwellen über die Karte, darunter steht der Fortschritt.
- Werden Dateien gelöscht (einzeln oder per Duplikat-Bereinigung), fliegt er zu jeder gelöschten Kachel und fegt sie zu Staub weg; danach steht da, wie viel Platz frei wurde.
- Klicks gehen durch ihn hindurch auf die Karte. Ist in Windows „Animationen anzeigen“ ausgeschaltet, bleibt er ruhig stehen.
- Bedienelemente (Schaltflächen, Listen, Tabellen, Menüs) kommen von ModernWpfUI (MIT-Lizenz) in einer dunklen Farbpalette; Farben und Panels stehen in `src/Spaceman.Wpf/Themes/Space.xaml`.
- Der Build gibt einige Screenshots der Oberfläche als Text (Base64) ins Build-Protokoll aus, damit man das Aussehen auch ohne Artefakt-Download prüfen kann.

### Bekannte Einschränkungen
- Es wird die logische Dateigröße gezählt, nicht die „Größe auf Datenträger“; Hardlinks werden beim Scan noch mehrfach gezählt (in der Duplikatsuche nicht).
- Symlinks/Junctions werden nicht verfolgt, Cloud-Platzhalter (OneDrive, nicht heruntergeladen) zählen als 0 Byte.
- Der gesamte Baum liegt im Arbeitsspeicher (grob 150–250 Byte pro Datei). Für Scans mit zig Millionen Dateien wird das später auf Streaming in die Datenbank umgestellt.
- Besitzer lesen ist langsam, besonders im Netzwerk (daher eine Option). Das Zugriffsdatum ist unter Windows oft nicht gepflegt.
- Passwörter werden nie gespeichert; sie bleiben nur im Arbeitsspeicher und gehen an Windows.

## Programm herunterladen

Jeder Push startet den Workflow **build** (GitHub → Actions). Dort unter *Artifacts* herunterladen:
- `Spaceman-Setup` – der **Installer** (`Spaceman-Setup-….exe`), oder
- `Spaceman-win-x64` – die einzelne `Spaceman.exe` (eigenständig, keine .NET-Installation nötig).

Der Workflow baut, führt alle Tests aus und startet dabei auch die echte Oberfläche (UI-Test mit Beispielordnern, einer lokalen SMB-Freigabe und echtem Löschen von Testdateien).

## Selbst bauen

```bash
dotnet test Spaceman.sln
dotnet publish src/Spaceman.Wpf -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## Aufbau

- `src/Spaceman.Core` – Scanner, Baum-Modell, Treemap-Layout, Auswertungen, Duplikate und Bereinigung, Netzwerk, CSV, SQLite-Speicher (ohne UI, getestet)
- `src/Spaceman.Wpf` – Oberfläche (WPF)
- `tests/Spaceman.Core.Tests` – Unit- und Integrationstests
- `tests/Spaceman.Wpf.Tests` – UI-Test mit dem echten Fenster
