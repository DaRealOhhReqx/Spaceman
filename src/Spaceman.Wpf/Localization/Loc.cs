using System.ComponentModel;
using System.Globalization;

namespace Spaceman.Wpf.Localization;

/// <summary>
/// Runtime-switchable UI texts (German is the default, English is selectable).
/// XAML: <c>{Binding [Key], Source={x:Static loc:Loc.Instance}}</c>. Code: <c>Loc.T("Key")</c>.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    private static readonly Dictionary<string, (string De, string En)> Table = new()
    {
        ["AppTitle"] = ("Spaceman – Festplatten-Analyse", "Spaceman – Disk Analyzer"),
        ["Scan"] = ("Scannen", "Scan"),
        ["Cancel"] = ("Abbrechen", "Cancel"),
        ["Browse"] = ("Durchsuchen…", "Browse…"),
        ["ExportCsv"] = ("Als CSV exportieren", "Export as CSV"),
        ["IncludeFiles"] = ("inkl. Dateien", "include files"),
        ["SaveScan"] = ("Scan speichern", "Save scan"),
        ["LoadScan"] = ("Scan laden", "Load scan"),
        ["Language"] = ("Sprache", "Language"),
        ["Errors"] = ("Fehler", "Errors"),
        ["Up"] = ("Eine Ebene hoch", "Up one level"),
        ["Ready"] = ("Bereit. Pfad wählen (z. B. C:\\ oder \\\\server\\freigabe) und „Scannen“ klicken.", "Ready. Choose a path (e.g. C:\\ or \\\\server\\share) and click “Scan”."),
        ["Scanning"] = ("Scanne…", "Scanning…"),
        ["Files"] = ("Dateien", "Files"),
        ["Folders"] = ("Ordner", "Folders"),
        ["Size"] = ("Größe", "Size"),
        ["SizeBytes"] = ("Größe (Bytes)", "Size (bytes)"),
        ["ModifiedCol"] = ("Geändert", "Modified"),
        ["Path"] = ("Pfad", "Path"),
        ["Type"] = ("Typ", "Type"),
        ["Folder"] = ("Ordner", "Folder"),
        ["File"] = ("Datei", "File"),
        ["Message"] = ("Meldung", "Message"),
        ["ScanDone"] = ("Scan abgeschlossen", "Scan finished"),
        ["ScanCancelled"] = ("Scan abgebrochen (Teilergebnis)", "Scan cancelled (partial result)"),
        ["ExportDone"] = ("Exportiert", "Exported"),
        ["SaveDone"] = ("Scan gespeichert", "Scan saved"),
        ["LoadDone"] = ("Scan geladen", "Scan loaded"),
        ["OpenInExplorer"] = ("Im Explorer anzeigen", "Show in Explorer"),
        ["CopyPath"] = ("Pfad kopieren", "Copy path"),
        ["MoreItems"] = ("… {0} weitere Elemente", "… {0} more items"),
        ["ErrorsTitle"] = ("Nicht erfasste Ordner (Zugriff verweigert o. Ä.)", "Folders not covered (access denied etc.)"),
        ["Modified"] = ("Geändert", "Modified"),
        ["Legend"] = ("Farben:", "Colors:"),
        ["CatImages"] = ("Bilder", "Images"),
        ["CatVideo"] = ("Video", "Video"),
        ["CatAudio"] = ("Audio", "Audio"),
        ["CatArchives"] = ("Archive", "Archives"),
        ["CatDocuments"] = ("Dokumente", "Documents"),
        ["CatCode"] = ("Code", "Code"),
        ["CatPrograms"] = ("Programme", "Programs"),
        ["CatOther"] = ("Sonstige", "Other"),
        ["CatFolder"] = ("Ordner (zu klein zum Öffnen)", "Folder (too small to open)"),
        ["HintCloud"] = ("Cloud-Platzhalter (nicht heruntergeladen), zählt als 0 Byte", "Cloud placeholder (not downloaded), counts as 0 bytes"),
        ["HintLink"] = ("Verknüpfung/Junction – nicht verfolgt", "Link/junction – not followed"),
        ["HintDenied"] = ("Zugriff verweigert – Größe unvollständig", "Access denied – size incomplete"),
        ["HintReadError"] = ("Lesefehler – Größe unvollständig", "Read error – size incomplete"),
        ["TabLargest"] = ("Größte Dateien", "Largest files"),
        ["TabOld"] = ("Alte Dateien", "Old files"),
        ["TabTypes"] = ("Dateitypen", "File types"),
        ["TabAge"] = ("Alter", "Age"),
        ["Scope"] = ("Umfang", "Scope"),
        ["ScopeAll"] = ("Gesamter Scan", "Whole scan"),
        ["ScopeCurrent"] = ("Aktueller Ordner", "Current folder"),
        ["MinSize"] = ("Mindestgröße", "Min. size"),
        ["MinSizeAll"] = ("Alle", "Any"),
        ["TypeFilter"] = ("Typ", "Type"),
        ["TypeAll"] = ("Alle Typen", "All types"),
        ["Search"] = ("Suche", "Search"),
        ["TopCount"] = ("Anzeigen", "Show"),
        ["DateBasis"] = ("Datum", "Date"),
        ["BasisModified"] = ("Geändert", "Modified"),
        ["BasisCreated"] = ("Erstellt", "Created"),
        ["BasisAccessed"] = ("Zugegriffen", "Accessed"),
        ["OlderThan"] = ("Älter als", "Older than"),
        ["Months6"] = ("6 Monate", "6 months"),
        ["Years1"] = ("1 Jahr", "1 year"),
        ["Years2"] = ("2 Jahre", "2 years"),
        ["Years3"] = ("3 Jahre", "3 years"),
        ["Years5"] = ("5 Jahre", "5 years"),
        ["Years10"] = ("10 Jahre", "10 years"),
        ["ColName"] = ("Name", "Name"),
        ["ColExt"] = ("Endung", "Extension"),
        ["ColCategory"] = ("Kategorie", "Category"),
        ["ColCount"] = ("Anzahl", "Count"),
        ["ColShare"] = ("Anteil", "Share"),
        ["ColAgeClass"] = ("Altersklasse", "Age class"),
        ["AgeUnder1Month"] = ("< 1 Monat", "< 1 month"),
        ["AgeUnder6Months"] = ("1–6 Monate", "1–6 months"),
        ["AgeUnder1Year"] = ("6–12 Monate", "6–12 months"),
        ["AgeYears1To3"] = ("1–3 Jahre", "1–3 years"),
        ["AgeOver3Years"] = ("> 3 Jahre", "> 3 years"),
        ["AgeUnknown"] = ("unbekannt", "unknown"),
        ["ExportList"] = ("Liste exportieren", "Export list"),
        ["NoExtension"] = ("(ohne Endung)", "(no extension)"),
        ["Calculating"] = ("Berechne…", "Calculating…"),
        ["SummaryFiles"] = ("{0} von {1} Dateien · {2} von {3}", "{0} of {1} files · {2} of {3}"),
        ["ColorBy"] = ("Farben nach", "Color by"),
        ["ColorType"] = ("Dateityp", "File type"),
        ["ColorAge"] = ("Alter", "Age"),
        ["ReadOwners"] = ("Besitzer erfassen", "Read owners"),
        ["ReadOwnersHint"] = ("Liest für jede Datei den Besitzer. Langsamer, im Netzwerk deutlich langsamer.", "Reads the owner of every file. Slower, much slower over the network."),
        ["SignIn"] = ("Anmelden…", "Sign in…"),
        ["SignedInAs"] = ("Angemeldet:", "Signed in:"),
        ["Shares"] = ("Freigaben…", "Shares…"),
        ["TabOwners"] = ("Besitzer", "Owners"),
        ["ColOwner"] = ("Besitzer", "Owner"),
        ["OwnerFilter"] = ("Besitzer", "Owner"),
        ["OwnerAll"] = ("Alle Besitzer", "All owners"),
        ["OwnerUnknown"] = ("(unbekannt)", "(unknown)"),
        ["ColorOwner"] = ("Besitzer", "Owner"),
        ["OwnerLegendOthers"] = ("Sonstige / unbekannt", "Others / unknown"),
        ["NoOwnerData"] = ("Keine Besitzerdaten. „Besitzer erfassen“ aktivieren und neu scannen.", "No owner data. Enable “Read owners” and scan again."),
        ["ResolvingOwners"] = ("Besitzernamen werden aufgelöst…", "Resolving owner names…"),
        ["Retries"] = ("Wiederholungen", "retries"),
        ["ConnectingTo"] = ("Verbinde mit {0}…", "Connecting to {0}…"),
        ["ServerOnlyHint"] = ("Das ist ein Server ohne Freigabe. Bitte eine Freigabe auswählen.", "This is a server without a share. Please choose a share."),
        ["NetHint1219"] = ("Windows erlaubt pro Server nur eine Anmeldung. Es besteht schon eine Verbindung mit anderen Anmeldedaten. Trenne sie zuerst, z. B. mit: net use \\\\server\\freigabe /delete", "Windows allows only one set of credentials per server. There is already a connection with other credentials. Disconnect it first, e.g. with: net use \\\\server\\share /delete"),
        ["CredTitle"] = ("Anmeldedaten für Netzwerkfreigaben", "Credentials for network shares"),
        ["CredUser"] = ("Benutzername (z. B. DOMÄNE\\benutzer)", "User name (e.g. DOMAIN\\user)"),
        ["CredPassword"] = ("Passwort", "Password"),
        ["CredNote"] = ("Gelten nur für diese Sitzung. Das Passwort wird nie gespeichert und nur an Windows übergeben, wenn ein Netzwerkpfad gescannt wird.", "Used for this session only. The password is never saved and only handed to Windows when a network path is scanned."),
        ["CredSignOut"] = ("Abmelden", "Sign out"),
        ["Ok"] = ("OK", "OK"),
        ["SharesTitle"] = ("Freigaben eines Servers", "Shares of a server"),
        ["SharesServer"] = ("Server", "Server"),
        ["SharesLoad"] = ("Laden", "Load"),
        ["SharesAdmin"] = ("Admin-Freigaben (C$ …) anzeigen", "Show administrative shares (C$ …)"),
        ["SharesUse"] = ("Übernehmen", "Use"),
        ["SharesRemark"] = ("Beschreibung", "Description"),
        ["SharesNone"] = ("Keine Freigaben gefunden.", "No shares found."),
        ["SharesFailed"] = ("Freigaben konnten nicht gelesen werden", "Shares could not be read"),
        ["Loading"] = ("Lade…", "Loading…"),
        ["TabDuplicates"] = ("Duplikate", "Duplicates"),
        ["DupFind"] = ("Duplikate suchen", "Find duplicates"),
        ["DupChecksum"] = ("Prüfsumme", "Checksum"),
        ["DupFast"] = ("Schnell (xxHash)", "Fast (xxHash)"),
        ["DupSecure"] = ("Sicher (SHA-256)", "Secure (SHA-256)"),
        ["DupKeepLabel"] = ("Behalten", "Keep"),
        ["DupRuleOldest"] = ("Älteste Kopie", "Oldest copy"),
        ["DupRuleNewest"] = ("Neueste Kopie", "Newest copy"),
        ["DupRuleShortest"] = ("Kürzester Pfad", "Shortest path"),
        ["DupRulePreferred"] = ("Kopie in Ordner …", "Copy in folder …"),
        ["DupDeleteLabel"] = ("Löschen", "Delete"),
        ["DupToRecycle"] = ("In den Papierkorb", "To the recycle bin"),
        ["DupPermanent"] = ("Endgültig löschen", "Delete permanently"),
        ["DupCleanup"] = ("Bereinigen…", "Clean up…"),
        ["DupColGroup"] = ("Gruppe", "Group"),
        ["DupColAction"] = ("Aktion", "Action"),
        ["DupKeep"] = ("Behalten", "Keep"),
        ["DupDelete"] = ("Löschen", "Delete"),
        ["DupProtected"] = ("Geschützt", "Protected"),
        ["DupSkipped"] = ("Übersprungen", "Skipped"),
        ["DupReasonProtected"] = ("Alle Kopien liegen in geschützten Ordnern oder sind Systemdateien.", "All copies are in protected folders or are system files."),
        ["DupReasonNoPreferred"] = ("Keine Kopie im bevorzugten Ordner.", "No copy in the preferred folder."),
        ["DupSummary"] = ("{0} Gruppen · {1} Dateien werden gelöscht · {2} werden frei", "{0} groups · {1} files will be deleted · {2} will be freed"),
        ["DupSummarySkipped"] = (" · {0} Gruppen übersprungen", " · {0} groups skipped"),
        ["DupNone"] = ("Keine Duplikate gefunden.", "No duplicates found."),
        ["DupNoScan"] = ("Zuerst einen Ordner scannen.", "Scan a folder first."),
        ["DupCancelled"] = ("Suche abgebrochen.", "Search cancelled."),
        ["DupStageGroup"] = ("Gruppiere nach Größe…", "Grouping by size…"),
        ["DupStagePartial"] = ("Vergleiche Dateianfang und -ende", "Comparing file start and end"),
        ["DupStageFull"] = ("Berechne Prüfsummen", "Computing checksums"),
        ["DupRead"] = ("gelesen", "read"),
        ["DupErrors"] = ("{0} Dateien konnten nicht gelesen werden.", "{0} files could not be read."),
        ["DupConfirmRecycle"] = ("{0} Dateien ({1}) werden in den Papierkorb verschoben.\n\nPro Gruppe bleibt eine Kopie erhalten. Jede Datei wird vorher noch einmal Byte für Byte mit der behaltenen Kopie verglichen.\n\nFortfahren?", "{0} files ({1}) will be moved to the recycle bin.\n\nOne copy per group is kept. Each file is compared byte by byte with the kept copy first.\n\nContinue?"),
        ["DupConfirmPermanent"] = ("ACHTUNG: {0} Dateien ({1}) werden ENDGÜLTIG gelöscht, ohne Papierkorb und nicht wiederherstellbar.\n\nPro Gruppe bleibt eine Kopie erhalten. Jede Datei wird vorher noch einmal Byte für Byte mit der behaltenen Kopie verglichen.\n\nFortfahren?", "WARNING: {0} files ({1}) will be deleted PERMANENTLY, without recycle bin and not recoverable.\n\nOne copy per group is kept. Each file is compared byte by byte with the kept copy first.\n\nContinue?"),
        ["DupConfirmPermanent2"] = ("Wirklich endgültig löschen?", "Really delete permanently?"),
        ["DupNetworkNote"] = ("{0} dieser Dateien liegen auf Netzlaufwerken. Dort gibt es keinen Papierkorb. Sie werden im Papierkorb-Modus übersprungen (Fehler im Protokoll).", "{0} of these files are on network drives. There is no recycle bin there. They are skipped in recycle bin mode (listed as errors in the log)."),
        ["DupReport"] = ("{0} Dateien gelöscht ({1} frei), {2} übersprungen, {3} fehlgeschlagen. Protokoll: {4}", "{0} files deleted ({1} freed), {2} skipped, {3} failed. Log: {4}"),
        ["DupReportCancelled"] = (" (abgebrochen)", " (cancelled)"),
        ["DupFailures"] = ("Nicht gelöscht:", "Not deleted:"),
        ["RestartAsAdmin"] = ("Als Administrator neu starten", "Restart as administrator"),
        ["RestartAsAdminHint"] = ("Nötig, wenn Dateien wegen fehlender Rechte nicht gelöscht werden können. Achtung: Verbundene Netzlaufwerke (Z:) sind dann nicht sichtbar, UNC-Pfade (\\\\server\\freigabe) schon.", "Needed if files cannot be deleted because of missing permissions. Note: mapped network drives (Z:) are not visible then, UNC paths (\\\\server\\share) are."),
        ["RunningAsAdmin"] = ("● Administrator", "● Administrator"),
        ["ExportReport"] = ("Bericht (Excel/PDF)…", "Report (Excel/PDF)…"),
        ["RepTitle"] = ("Spaceman – Bericht", "Spaceman – Report"),
        ["RepSummary"] = ("Zusammenfassung", "Summary"),
        ["RepSource"] = ("Gescannter Pfad", "Scanned path"),
        ["RepScope"] = ("Ausgewerteter Ordner", "Analyzed folder"),
        ["RepScanned"] = ("Gescannt am", "Scanned on"),
        ["RepDuration"] = ("Dauer des Scans", "Scan duration"),
        ["RepTotalSize"] = ("Gesamtgröße", "Total size"),
        ["RepErrors"] = ("Nicht lesbare Ordner", "Unreadable folders"),
        ["RepFilter"] = ("Filter", "Filter"),
        ["RepTreemap"] = ("Treemap", "Treemap"),
        ["RepDepth"] = ("Tiefe", "Depth"),
        ["RepPage"] = ("Seite", "Page"),
        ["RepOf"] = ("von", "of"),
        ["RepTruncated"] = ("{0} von {1} Zeilen (die vollständige Liste steht in der Excel-Datei)", "{0} of {1} rows (the Excel file has the full list)"),
        ["RepGeneratedBy"] = ("Erstellt mit Spaceman", "Created with Spaceman"),
        ["ReportDone"] = ("Bericht gespeichert", "Report saved"),
        ["ReportFailed"] = ("Bericht konnte nicht erstellt werden", "The report could not be created"),
        ["PathPlaceholderError"] = ("Bitte einen Pfad angeben.", "Please enter a path."),
    };

    private string _language = "de";

    public static Loc Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>"de" or "en".</summary>
    public string Language
    {
        get => _language;
        set
        {
            var normalized = value == "en" ? "en" : "de";
            if (_language == normalized)
            {
                return;
            }

            _language = normalized;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        }
    }

    public CultureInfo Culture => _language == "en" ? new CultureInfo("en-US") : new CultureInfo("de-DE");

    public string this[string key] =>
        Table.TryGetValue(key, out var texts) ? (_language == "en" ? texts.En : texts.De) : key;

    public static string T(string key) => Instance[key];
}
