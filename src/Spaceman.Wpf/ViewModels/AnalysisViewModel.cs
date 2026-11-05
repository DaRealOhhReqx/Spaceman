using System.Globalization;
using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;
using Spaceman.Core.Util;
using Spaceman.Wpf.Controls;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.ViewModels;

/// <summary>What the report needs from the analysis tabs: the same scope and filters the user is looking at.</summary>
public sealed record ReportInput(
    Node Scope,
    FileFilter Filter,
    AgeBasis AgeBasis,
    DateTime OlderThanUtc,
    int TopCount,
    IReadOnlyList<OwnerInfo> Owners,
    string? FilterDescription);

/// <summary>One entry of the treemap legend in "color by owner" mode. A null name stands for "all other owners".</summary>
public sealed record OwnerLegendEntry(string? Name, Brush Brush);

/// <summary>
/// Filters and results of the analysis tabs (largest files, old files, file types, age, owners).
/// Results are recalculated in the background whenever the scan, the folder or a filter changes.
/// </summary>
public sealed class AnalysisViewModel : ViewModelBase
{
    private static readonly long[] MinSizes = { 0, 1L << 20, 10L << 20, 100L << 20, 1L << 30 };
    private static readonly int[] TopCounts = { 100, 1000, 10000 };
    private static readonly int[] ThresholdMonths = { 6, 12, 24, 36, 60, 120 };

    private sealed record Snapshot(
        IReadOnlyList<FileRow> Largest,
        IReadOnlyList<FileRow> Old,
        IReadOnlyList<TypeRow> Types,
        IReadOnlyList<AgeRow> Ages,
        IReadOnlyList<OwnerRow> Owners,
        string LargestSummary,
        string OldSummary);

    private Node? _root;
    private Node? _current;
    private IReadOnlyList<OwnerInfo> _owners = Array.Empty<OwnerInfo>();
    private List<int?> _ownerChoiceIds = new() { null };
    private int _version;
    private int _paletteVersion;

    private int _scopeIndex;
    private int _minSizeIndex;
    private int _typeFilterIndex;
    private int _ownerFilterIndex;
    private int _topCountIndex = 1;
    private int _ageBasisIndex;
    private int _thresholdIndex = 1;
    private int _selectedTab;
    private string _searchText = string.Empty;
    private bool _isBusy;
    private bool _hasOwners;

    private IReadOnlyList<FileRow> _largestFiles = Array.Empty<FileRow>();
    private IReadOnlyList<FileRow> _oldFiles = Array.Empty<FileRow>();
    private IReadOnlyList<TypeRow> _types = Array.Empty<TypeRow>();
    private IReadOnlyList<AgeRow> _ages = Array.Empty<AgeRow>();
    private IReadOnlyList<OwnerRow> _ownerRows = Array.Empty<OwnerRow>();
    private IReadOnlyList<string> _ownerChoices = Array.Empty<string>();
    private IReadOnlyDictionary<int, Brush> _ownerBrushes = new Dictionary<int, Brush>();
    private IReadOnlyList<OwnerLegendEntry> _ownerLegend = Array.Empty<OwnerLegendEntry>();
    private string _largestSummary = string.Empty;
    private string _oldSummary = string.Empty;

    /// <summary>Raised when the colors of the owners (treemap + legend) were recalculated.</summary>
    public event EventHandler? OwnerPaletteChanged;

    /// <summary>0 = whole scan, 1 = folder currently shown in the treemap.</summary>
    public int ScopeIndex
    {
        get => _scopeIndex;
        set => Change(ref _scopeIndex, value);
    }

    public int MinSizeIndex
    {
        get => _minSizeIndex;
        set => Change(ref _minSizeIndex, value);
    }

    /// <summary>0 = all types, 1.. = <see cref="FileCategory"/> in enum order.</summary>
    public int TypeFilterIndex
    {
        get => _typeFilterIndex;
        set => Change(ref _typeFilterIndex, value);
    }

    /// <summary>Index into <see cref="OwnerChoices"/>: 0 = all owners.</summary>
    public int OwnerFilterIndex
    {
        get => _ownerFilterIndex;
        set
        {
            if (value >= 0) // the combo box sends -1 while its item list is being replaced
            {
                Change(ref _ownerFilterIndex, value);
            }
        }
    }

    public int TopCountIndex
    {
        get => _topCountIndex;
        set => Change(ref _topCountIndex, value);
    }

    public int AgeBasisIndex
    {
        get => _ageBasisIndex;
        set
        {
            if (Change(ref _ageBasisIndex, value))
            {
                Raise(nameof(AgeBasis));
            }
        }
    }

    public int ThresholdIndex
    {
        get => _thresholdIndex;
        set => Change(ref _thresholdIndex, value);
    }

    public string SearchText
    {
        get => _searchText;
        set => Change(ref _searchText, value ?? string.Empty);
    }

    public int SelectedTab
    {
        get => _selectedTab;
        set => Set(ref _selectedTab, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    /// <summary>True if the scan contains owner information.</summary>
    public bool HasOwners
    {
        get => _hasOwners;
        private set => Set(ref _hasOwners, value);
    }

    public AgeBasis AgeBasis => (AgeBasis)Math.Clamp(_ageBasisIndex, 0, 2);

    /// <summary>The folder the analyses currently look at: the whole scan or the folder shown in the treemap (see "scope").</summary>
    public Node? CurrentScope => _scopeIndex == 1 ? _current : _root;

    public IReadOnlyList<FileRow> LargestFiles
    {
        get => _largestFiles;
        private set => Set(ref _largestFiles, value);
    }

    public IReadOnlyList<FileRow> OldFiles
    {
        get => _oldFiles;
        private set => Set(ref _oldFiles, value);
    }

    public IReadOnlyList<TypeRow> Types
    {
        get => _types;
        private set => Set(ref _types, value);
    }

    public IReadOnlyList<AgeRow> Ages
    {
        get => _ages;
        private set => Set(ref _ages, value);
    }

    public IReadOnlyList<OwnerRow> Owners
    {
        get => _ownerRows;
        private set => Set(ref _ownerRows, value);
    }

    /// <summary>Entries of the owner filter: "all owners", every owner by name, "(unknown)".</summary>
    public IReadOnlyList<string> OwnerChoices
    {
        get => _ownerChoices;
        private set => Set(ref _ownerChoices, value);
    }

    /// <summary>Treemap color per owner id (the largest owners; everyone else is drawn in a neutral color).</summary>
    public IReadOnlyDictionary<int, Brush> OwnerBrushes
    {
        get => _ownerBrushes;
        private set => Set(ref _ownerBrushes, value);
    }

    public IReadOnlyList<OwnerLegendEntry> OwnerLegend => _ownerLegend;

    public string LargestSummary
    {
        get => _largestSummary;
        private set => Set(ref _largestSummary, value);
    }

    public string OldSummary
    {
        get => _oldSummary;
        private set => Set(ref _oldSummary, value);
    }

    /// <summary>The scope and filters currently set, for the report. Null if nothing was scanned yet.</summary>
    public ReportInput? CreateReportInput()
    {
        var scope = CurrentScope;
        if (scope is null)
        {
            return null;
        }

        var filter = new FileFilter
        {
            MinSize = MinSizes[Math.Clamp(_minSizeIndex, 0, MinSizes.Length - 1)],
            Category = _typeFilterIndex <= 0 ? null : (FileCategory)(_typeFilterIndex - 1),
            OwnerId = SelectedOwnerId,
            Text = string.IsNullOrWhiteSpace(_searchText) ? null : _searchText.Trim(),
        };
        var cutoff = DateTime.UtcNow.AddMonths(-ThresholdMonths[Math.Clamp(_thresholdIndex, 0, ThresholdMonths.Length - 1)]);
        return new ReportInput(
            scope,
            filter,
            AgeBasis,
            cutoff,
            TopCounts[Math.Clamp(_topCountIndex, 0, TopCounts.Length - 1)],
            _owners,
            DescribeFilter());
    }

    private string? DescribeFilter()
    {
        var culture = Loc.Instance.Culture;
        var parts = new List<string>();
        if (_minSizeIndex > 0)
        {
            parts.Add($"{Loc.T("MinSize")}: >= {SizeFormatter.Format(MinSizes[Math.Clamp(_minSizeIndex, 0, MinSizes.Length - 1)], culture)}");
        }

        if (_typeFilterIndex > 0)
        {
            parts.Add($"{Loc.T("TypeFilter")}: {Loc.T("Cat" + (FileCategory)(_typeFilterIndex - 1))}");
        }

        if (SelectedOwnerId is { } owner)
        {
            var name = owner >= 0 && owner < _owners.Count ? _owners[owner].Name : Loc.T("OwnerUnknown");
            parts.Add($"{Loc.T("OwnerFilter")}: {name}");
        }

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            parts.Add($"{Loc.T("Search")}: {_searchText.Trim()}");
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>Called when a scan was loaded: both the whole tree and the shown folder are the new root.</summary>
    public void SetContext(Node? root, Node? current, IReadOnlyList<OwnerInfo>? owners = null)
    {
        _root = root;
        _current = current;
        _owners = owners ?? Array.Empty<OwnerInfo>();
        HasOwners = _owners.Count > 0;
        RebuildOwnerChoices(keepSelection: false);
        Refresh();
        _ = ComputeOwnerPaletteAsync(root, _owners);
    }

    /// <summary>Called when the treemap shows another folder.</summary>
    public void SetCurrent(Node? current)
    {
        _current = current;
        if (_scopeIndex == 1)
        {
            Refresh();
        }
    }

    /// <summary>Called when the UI language changed: texts in the lists and the owner filter depend on it.</summary>
    public void OnLanguageChanged()
    {
        RebuildOwnerChoices(keepSelection: true);
        Refresh();
    }

    public void Refresh() => _ = RefreshAsync();

    private int? SelectedOwnerId =>
        _ownerFilterIndex >= 0 && _ownerFilterIndex < _ownerChoiceIds.Count ? _ownerChoiceIds[_ownerFilterIndex] : null;

    private void RebuildOwnerChoices(bool keepSelection)
    {
        var previous = keepSelection ? SelectedOwnerId : null;

        var ids = new List<int?> { null };
        var texts = new List<string> { Loc.T("OwnerAll") };
        foreach (var id in Enumerable.Range(0, _owners.Count).OrderBy(i => _owners[i].Name, StringComparer.OrdinalIgnoreCase))
        {
            ids.Add(id);
            texts.Add(_owners[id].Name);
        }

        if (_owners.Count > 0)
        {
            ids.Add(-1);
            texts.Add(Loc.T("OwnerUnknown"));
        }

        _ownerChoiceIds = ids;
        OwnerChoices = texts; // the combo box resets its selection while the list is replaced ...
        _ownerFilterIndex = Math.Max(0, ids.IndexOf(previous));
        Raise(nameof(OwnerFilterIndex)); // ... so the selection is pushed back afterwards

        // The combo box may clear its selection only after it has taken the new list (seen when switching the
        // language: the filter then looked empty). Push the selection once more when that is done.
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() => Raise(nameof(OwnerFilterIndex))));
    }

    private bool Change(ref int field, int value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!Set(ref field, value, name))
        {
            return false;
        }

        Refresh();
        return true;
    }

    private bool Change(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!Set(ref field, value, name))
        {
            return false;
        }

        Refresh();
        return true;
    }

    private async Task RefreshAsync()
    {
        var version = ++_version;
        try
        {
            await Task.Delay(200); // typing in the search box must not start a calculation per key
            if (version != _version)
            {
                return;
            }

            var scope = _scopeIndex == 1 ? _current : _root;
            if (scope is null)
            {
                Apply(new Snapshot(
                    Array.Empty<FileRow>(), Array.Empty<FileRow>(), Array.Empty<TypeRow>(), Array.Empty<AgeRow>(),
                    Array.Empty<OwnerRow>(), string.Empty, string.Empty));
                IsBusy = false;
                return;
            }

            var now = DateTime.UtcNow;
            var filter = new FileFilter
            {
                MinSize = MinSizes[Math.Clamp(_minSizeIndex, 0, MinSizes.Length - 1)],
                Category = _typeFilterIndex <= 0 ? null : (FileCategory)(_typeFilterIndex - 1),
                OwnerId = SelectedOwnerId,
                Text = string.IsNullOrWhiteSpace(_searchText) ? null : _searchText.Trim(),
            };
            var basis = AgeBasis;
            var limit = TopCounts[Math.Clamp(_topCountIndex, 0, TopCounts.Length - 1)];
            var cutoff = now.AddMonths(-ThresholdMonths[Math.Clamp(_thresholdIndex, 0, ThresholdMonths.Length - 1)]);
            var culture = Loc.Instance.Culture;
            var owners = _owners;

            IsBusy = true;
            var snapshot = await Task.Run(() => Compute(scope, filter, basis, cutoff, limit, now, culture, owners));
            if (version != _version)
            {
                return; // a newer calculation is already running
            }

            Apply(snapshot);
            IsBusy = false;
        }
        catch (Exception ex)
        {
            if (version == _version)
            {
                IsBusy = false;
                LargestSummary = ex.Message;
            }
        }
    }

    private static Snapshot Compute(
        Node scope,
        FileFilter filter,
        AgeBasis basis,
        DateTime cutoff,
        int limit,
        DateTime now,
        CultureInfo culture,
        IReadOnlyList<OwnerInfo> owners)
    {
        var largest = Analyzer.LargestFiles(scope, filter, limit);
        var old = Analyzer.OldFiles(scope, filter, basis, cutoff, limit);
        var types = Analyzer.FileTypes(scope, filter);
        var ages = Analyzer.AgeDistribution(scope, filter, basis, now);
        var ownerStats = owners.Count > 0 ? Analyzer.OwnerStats(scope, filter) : Array.Empty<OwnerStat>();

        var typeTotal = types.Sum(t => t.Size);
        var ageTotal = ages.Sum(a => a.Size);
        var ownerTotal = ownerStats.Sum(o => o.Size);
        return new Snapshot(
            largest.Items.Select(n => new FileRow(n, basis, culture, owners)).ToList(),
            old.Items.Select(n => new FileRow(n, basis, culture, owners)).ToList(),
            types.Select(t => new TypeRow(t, typeTotal, culture)).ToList(),
            ages.Select(a => new AgeRow(a, ageTotal, culture)).ToList(),
            ownerStats.Select(o => new OwnerRow(o, owners, ownerTotal, culture)).ToList(),
            Summary(largest, culture),
            Summary(old, culture));
    }

    private static string Summary(FileListResult result, CultureInfo culture)
    {
        var shownSize = result.Items.Sum(n => n.Size);
        return string.Format(
            culture,
            Loc.T("SummaryFiles"),
            result.Items.Count.ToString("N0", culture),
            result.TotalCount.ToString("N0", culture),
            SizeFormatter.Format(shownSize, culture),
            SizeFormatter.Format(result.TotalSize, culture));
    }

    private void Apply(Snapshot snapshot)
    {
        LargestFiles = snapshot.Largest;
        OldFiles = snapshot.Old;
        Types = snapshot.Types;
        Ages = snapshot.Ages;
        Owners = snapshot.Owners;
        LargestSummary = snapshot.LargestSummary;
        OldSummary = snapshot.OldSummary;
    }

    /// <summary>
    /// Ranks the owners over the whole scan (independent of filters) and gives the largest ones a color,
    /// so a person keeps the same color while filtering or navigating.
    /// </summary>
    private async Task ComputeOwnerPaletteAsync(Node? root, IReadOnlyList<OwnerInfo> owners)
    {
        var version = ++_paletteVersion;
        try
        {
            IReadOnlyList<OwnerStat> stats = Array.Empty<OwnerStat>();
            if (root is not null && owners.Count > 0)
            {
                stats = await Task.Run(() => Analyzer.OwnerStats(root, FileFilter.None));
            }

            if (version != _paletteVersion)
            {
                return;
            }

            var known = stats.Where(s => s.OwnerId >= 0 && s.OwnerId < owners.Count).ToList();
            var brushes = new Dictionary<int, Brush>();
            var legend = new List<OwnerLegendEntry>();
            foreach (var stat in known.Take(CategoryColors.OwnerPalette.Count))
            {
                var brush = CategoryColors.OwnerPalette[brushes.Count];
                brushes[stat.OwnerId] = brush;
                legend.Add(new OwnerLegendEntry(owners[stat.OwnerId].Name, brush));
            }

            if (known.Count > CategoryColors.OwnerPalette.Count || stats.Any(s => s.OwnerId < 0))
            {
                legend.Add(new OwnerLegendEntry(null, CategoryColors.OwnerOther));
            }

            OwnerBrushes = brushes;
            _ownerLegend = legend;
            Raise(nameof(OwnerLegend));
            OwnerPaletteChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception)
        {
            // The palette is cosmetic; the treemap then shows the neutral color.
        }
    }

    /// <summary>The table of the selected tab as text, ready to be written as CSV. Null if there is nothing to export.</summary>
    public (string FileName, IReadOnlyList<string> Headers, List<IReadOnlyList<string>> Rows)? BuildExport()
    {
        var iso = "yyyy-MM-dd HH:mm:ss";
        var inv = CultureInfo.InvariantCulture;
        var rows = new List<IReadOnlyList<string>>();

        switch (_selectedTab)
        {
            case 0:
            case 1:
            {
                var source = _selectedTab == 0 ? _largestFiles : _oldFiles;
                foreach (var r in source)
                {
                    rows.Add(new[]
                    {
                        r.Node!.FullPath,
                        r.Name,
                        r.SizeBytes.ToString(inv),
                        r.SizeText,
                        Analyzer.IsUnknownDate(r.Date) ? string.Empty : r.Date.ToLocalTime().ToString(iso, inv),
                        r.OwnerText,
                        r.Node.Extension,
                    });
                }

                var headers = new[]
                {
                    Loc.T("Path"), Loc.T("ColName"), Loc.T("SizeBytes"), Loc.T("Size"), Loc.T("DateBasis"),
                    Loc.T("ColOwner"), Loc.T("ColExt"),
                };
                return (_selectedTab == 0 ? "spaceman-largest-files.csv" : "spaceman-old-files.csv", headers, rows);
            }

            case 2:
                foreach (var r in _types)
                {
                    rows.Add(new[]
                    {
                        r.ExtensionText, r.CategoryText, r.Count.ToString(inv), r.SizeBytes.ToString(inv), r.SizeText,
                        r.Percent.ToString("0.0", inv),
                    });
                }

                return ("spaceman-file-types.csv",
                    new[] { Loc.T("ColExt"), Loc.T("ColCategory"), Loc.T("ColCount"), Loc.T("SizeBytes"), Loc.T("Size"), Loc.T("ColShare") + " %" },
                    rows);

            case 3:
                foreach (var r in _ages)
                {
                    rows.Add(new[]
                    {
                        r.Label, r.Count.ToString(inv), r.SizeBytes.ToString(inv), r.SizeText, r.Percent.ToString("0.0", inv),
                    });
                }

                return ("spaceman-age.csv",
                    new[] { Loc.T("ColAgeClass"), Loc.T("ColCount"), Loc.T("SizeBytes"), Loc.T("Size"), Loc.T("ColShare") + " %" },
                    rows);

            case 4:
                foreach (var r in _ownerRows)
                {
                    rows.Add(new[]
                    {
                        r.Name, r.Count.ToString(inv), r.SizeBytes.ToString(inv), r.SizeText, r.Percent.ToString("0.0", inv),
                    });
                }

                return ("spaceman-owners.csv",
                    new[] { Loc.T("ColOwner"), Loc.T("ColCount"), Loc.T("SizeBytes"), Loc.T("Size"), Loc.T("ColShare") + " %" },
                    rows);

            default:
                return null;
        }
    }
}
