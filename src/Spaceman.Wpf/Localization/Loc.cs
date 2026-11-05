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
