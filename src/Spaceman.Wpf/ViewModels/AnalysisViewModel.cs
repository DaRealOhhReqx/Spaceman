using System.Globalization;
using Spaceman.Core.Analysis;
using Spaceman.Core.Model;
using Spaceman.Core.Util;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.ViewModels;

/// <summary>
/// Filters and results of the analysis tabs (largest files, old files, file types, age).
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
        string LargestSummary,
        string OldSummary);

    private Node? _root;
    private Node? _current;
    private int _version;

    private int _scopeIndex;
    private int _minSizeIndex;
    private int _typeFilterIndex;
    private int _topCountIndex = 1;
    private int _ageBasisIndex;
    private int _thresholdIndex = 1;
    private int _selectedTab;
    private string _searchText = string.Empty;
    private bool _isBusy;

    private IReadOnlyList<FileRow> _largestFiles = Array.Empty<FileRow>();
    private IReadOnlyList<FileRow> _oldFiles = Array.Empty<FileRow>();
    private IReadOnlyList<TypeRow> _types = Array.Empty<TypeRow>();
    private IReadOnlyList<AgeRow> _ages = Array.Empty<AgeRow>();
    private string _largestSummary = string.Empty;
    private string _oldSummary = string.Empty;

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

    public AgeBasis AgeBasis => (AgeBasis)Math.Clamp(_ageBasisIndex, 0, 2);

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

    /// <summary>Called when a scan was loaded: both the whole tree and the shown folder are the new root.</summary>
    public void SetContext(Node? root, Node? current)
    {
        _root = root;
        _current = current;
        Refresh();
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

    public void Refresh() => _ = RefreshAsync();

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
                    string.Empty, string.Empty));
                IsBusy = false;
                return;
            }

            var now = DateTime.UtcNow;
            var filter = new FileFilter
            {
                MinSize = MinSizes[Math.Clamp(_minSizeIndex, 0, MinSizes.Length - 1)],
                Category = _typeFilterIndex <= 0 ? null : (FileCategory)(_typeFilterIndex - 1),
                Text = string.IsNullOrWhiteSpace(_searchText) ? null : _searchText.Trim(),
            };
            var basis = AgeBasis;
            var limit = TopCounts[Math.Clamp(_topCountIndex, 0, TopCounts.Length - 1)];
            var cutoff = now.AddMonths(-ThresholdMonths[Math.Clamp(_thresholdIndex, 0, ThresholdMonths.Length - 1)]);
            var culture = Loc.Instance.Culture;

            IsBusy = true;
            var snapshot = await Task.Run(() => Compute(scope, filter, basis, cutoff, limit, now, culture));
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
        Node scope, FileFilter filter, AgeBasis basis, DateTime cutoff, int limit, DateTime now, CultureInfo culture)
    {
        var largest = Analyzer.LargestFiles(scope, filter, limit);
        var old = Analyzer.OldFiles(scope, filter, basis, cutoff, limit);
        var types = Analyzer.FileTypes(scope, filter);
        var ages = Analyzer.AgeDistribution(scope, filter, basis, now);

        var typeTotal = types.Sum(t => t.Size);
        var ageTotal = ages.Sum(a => a.Size);
        return new Snapshot(
            largest.Items.Select(n => new FileRow(n, basis, culture)).ToList(),
            old.Items.Select(n => new FileRow(n, basis, culture)).ToList(),
            types.Select(t => new TypeRow(t, typeTotal, culture)).ToList(),
            ages.Select(a => new AgeRow(a, ageTotal, culture)).ToList(),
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
        LargestSummary = snapshot.LargestSummary;
        OldSummary = snapshot.OldSummary;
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
                        r.Node.Extension,
                    });
                }

                var headers = new[]
                {
                    Loc.T("Path"), Loc.T("ColName"), Loc.T("SizeBytes"), Loc.T("Size"), Loc.T("DateBasis"), Loc.T("ColExt"),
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

            default:
                return null;
        }
    }
}
