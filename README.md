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
| **Weltraum-Design mit allem**: Mond, Galaxie, Nebel, Sternschnuppen, Satellit, Mondstaub, leuchtende Glas-Panels, schimmernder Schriftzug, Astronaut mit Besen | ✅ |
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
- Die volle Show: Indigo-Schwarz mit drei Nebeln (Indigo, Magenta, Türkis), einer fernen Spiralgalaxie, dichtem Sternenfeld, einem leuchtenden **Mond** oben rechts (viele Krater mit Licht und Schatten, heller Lichtrand, weiche Schattengrenze, pulsierende Korona, ein kleiner Satellit umkreist ihn; scheint durch die Glas-Kopfzeile) und einem Planeten mit blauer Atmosphäre unten rechts.
- In Bewegung: funkelnde Sterne, Sternschnuppen, ein Satellit mit rotem Blinklicht, langsam treibender Mondstaub (24 Bilder pro Sekunde auf einer kleinen eigenen Ebene; aus bei minimiertem Fenster oder wenn Windows-Animationen aus sind).
- Glas-Panels mit weichem Leuchten, einem langsam um den Rand wandernden Lichtverlauf, leuchtenden Eckwinkeln und gesperrten Titeln mit pulsierendem Punkt.
- Kopfzeile: schwebendes Logo mit kreisendem Mond, schimmernder „S P A C E M A N“-Schriftzug, fließende Polarlicht-Linie; **eine Zeile** statt einer Wand aus Schaltflächen (Pfad, Durchsuchen, Netzwerk, **Scannen** mit Scan-Optionen, Abbrechen nur beim Scan; Menüs **Datei** und **Einstellungen**).
- Schaltflächen leuchten unter der Maus; „Scannen“ hat einen Violett-Cyan-Verlauf, pulsierendes Leuchten und einen Lichtstreif, der darüberläuft.
- Speicherkarte: Kacheln wie Kissen schattiert, kräftige Farben, Leuchten unter der Maus, Auswahl mit Magenta-Glühen.
- Das Symbol (`tools/make-icon.py` zeichnet es und schreibt `Spaceman.ico` und `Assets/Logo.png`): ein Astronaut, der mit einem Besen den Mondstaub wegfegt.
- Bedienelemente kommen von ModernWpfUI (MIT-Lizenz) in einer dunklen Palette; Farben, Panels und Schaltflächen stehen in `src/Spaceman.Wpf/Themes/Space.xaml`.

### Der Spaceman auf der Speicherkarte
- Als Chibi-Astronaut (großer Helm, runder Körper, kurze Arme und Beine), aber realistisch gezeichnet wie eine kleine Sammelfigur: Raumanzug mit Kontrollmodul, Missions-Abzeichen, rotem Streifen und Gürtel mit goldener Schnalle, Rucksack mit blinkender Antenne und Düsen, dicke Stiefel, Fäustlinge, Helm mit Seitenlampe.
- Goldvisier im Metallrahmen: darin spiegeln sich der schwarze Himmel mit funkelnden Sternen und der Erde, die helle Mondoberfläche und die Sonne.
- Licht von vorne oben: Arme und Beine wie Zylinder schattiert, blaues Randlicht, weiche Schatten unter dem Helm und am Boden; Holzbesen mit einzelnen Strohhalmen.
- Comic-Effekte: beim Wegfegen ploppt „SWUSCH!“ über dem Besen auf, danach eine Sprechblase „SAUBER!“ mit dem freigeräumten Platz; im Flug Düsenstrahlen aus dem Rucksack und baumelnde Beine, der Besen sprüht Sternenstaub.
- Solange nichts gescannt ist, steht er auf der Mondoberfläche und fegt ein bisschen Mondstaub.
- Er schwebt in einer Ecke der Speicherkarte und fliegt in die andere Ecke, wenn die Maus ihm zu nahe kommt; ab und zu fegt er ein bisschen.
- Beim Fliegen zieht er eine Düsenspur; beim Scannen fliegt er mit Radarwellen über die Karte, darunter steht der Fortschritt.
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
