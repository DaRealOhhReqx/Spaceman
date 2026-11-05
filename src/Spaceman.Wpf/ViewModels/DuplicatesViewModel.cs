using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Model;
using Spaceman.Core.Network;
using Spaceman.Core.Util;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.ViewModels;

/// <summary>
/// The "duplicates" tab: searching for files with identical content, previewing which copies would be deleted
/// (the table always shows the plan), and cleaning up after confirmation.
/// </summary>
public sealed class DuplicatesViewModel : ViewModelBase
{
    private static readonly long[] MinSizes = { 100L << 10, 1L << 20, 10L << 20, 100L << 20, 1L << 30 };

    private readonly Func<Node?> _scope;
    private readonly Action<IReadOnlyList<Node>> _filesRemoved;
    private readonly Action<string> _setStatus;
    private readonly Func<bool> _canStart;

    private CancellationTokenSource? _cts;
    private List<DuplicateGroup> _groups = new();
    private CleanupPlan? _plan;

    private int _minSizeIndex = 1;
    private int _algorithmIndex;
    private int _ruleIndex;
    private int _deleteModeIndex;
    private string _preferredFolder = string.Empty;
    private bool _isBusy;
    private bool _hasResults;
    private string _progressText = string.Empty;
    private string _summary = string.Empty;
    private IReadOnlyList<DuplicateRow> _rows = Array.Empty<DuplicateRow>();

    /// <param name="scope">Gives the folder (or whole scan) to search in.</param>
    /// <param name="filesRemoved">Called after files were deleted, so the scanned tree can be updated.</param>
    /// <param name="setStatus">Shows a message in the status bar.</param>
    /// <param name="canStart">False while something else (e.g. a scan) is running.</param>
    public DuplicatesViewModel(
        Func<Node?> scope,
        Action<IReadOnlyList<Node>> filesRemoved,
        Action<string> setStatus,
        Func<bool> canStart)
    {
        _scope = scope;
        _filesRemoved = filesRemoved;
        _setStatus = setStatus;
        _canStart = canStart;

        FindCommand = new RelayCommand(async _ => await FindAsync(), _ => !IsBusy && _canStart());
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsBusy);
        CleanupCommand = new RelayCommand(async _ => await CleanupAsync(), _ => CanCleanup);
        BrowseFolderCommand = new RelayCommand(_ => BrowseFolder(), _ => !IsBusy);
    }

    public ICommand FindCommand { get; }

    public ICommand CancelCommand { get; }

    public ICommand CleanupCommand { get; }

    public ICommand BrowseFolderCommand { get; }

    /// <summary>Asks a yes/no question (text, title). Replaceable, so tests do not open dialogs.</summary>
    public Func<string, string, bool> Confirm { get; set; } = (text, title) =>
        MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>Shows information (text, title). Replaceable, so tests do not open dialogs.</summary>
    public Action<string, string> Notify { get; set; } = (text, title) =>
        MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>Folder for the cleanup logs.</summary>
    public string LogDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spaceman", "logs");

    /// <summary>Creates the checksum cache for a search; null = no cache. Replaceable for tests.</summary>
    public Func<IHashCache?> CacheFactory { get; set; } = () => new SqliteHashCache(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spaceman", "hashcache.db"));

    /// <summary>Index into 100 KB, 1 MB, 10 MB, 100 MB, 1 GB.</summary>
    public int MinSizeIndex
    {
        get => _minSizeIndex;
        set => Set(ref _minSizeIndex, value);
    }

    /// <summary>0 = fast (xxHash), 1 = SHA-256.</summary>
    public int AlgorithmIndex
    {
        get => _algorithmIndex;
        set => Set(ref _algorithmIndex, value);
    }

    /// <summary>0 = oldest, 1 = newest, 2 = shortest path, 3 = copy in the preferred folder (see <see cref="KeepRule"/>).</summary>
    public int RuleIndex
    {
        get => _ruleIndex;
        set
        {
            if (Set(ref _ruleIndex, value))
            {
                Raise(nameof(NeedsPreferredFolder));
                Replan();
            }
        }
    }

    /// <summary>0 = recycle bin, 1 = permanently.</summary>
    public int DeleteModeIndex
    {
        get => _deleteModeIndex;
        set
        {
            if (Set(ref _deleteModeIndex, value))
            {
                Raise(nameof(PermanentDelete));
            }
        }
    }

    public string PreferredFolder
    {
        get => _preferredFolder;
        set
        {
            if (Set(ref _preferredFolder, value ?? string.Empty))
            {
                Replan();
            }
        }
    }

    public bool NeedsPreferredFolder => _ruleIndex == (int)KeepRule.PreferredFolder;

    public bool PermanentDelete => _deleteModeIndex == 1;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                Raise(nameof(CanCleanup));
            }
        }
    }

    public bool HasResults
    {
        get => _hasResults;
        private set => Set(ref _hasResults, value);
    }

    public bool CanCleanup => !_isBusy && _canStart() && (_plan?.FilesToDelete ?? 0) > 0;

    public string ProgressText
    {
        get => _progressText;
        private set => Set(ref _progressText, value);
    }

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public IReadOnlyList<DuplicateRow> Rows
    {
        get => _rows;
        private set => Set(ref _rows, value);
    }

    /// <summary>The cleanup that would be carried out now (null if nothing was found).</summary>
    public CleanupPlan? Plan => _plan;

    /// <summary>The most recent cleanup report (null before the first cleanup).</summary>
    public CleanupReport? LastReport { get; private set; }

    /// <summary>Path of the log written by the most recent cleanup.</summary>
    public string? LastLogPath { get; private set; }

    /// <summary>Forgets all results (a new scan replaced the tree they refer to).</summary>
    public void Clear()
    {
        _groups = new List<DuplicateGroup>();
        ProgressText = string.Empty;
        Replan();
    }

    /// <summary>The UI language changed: the table texts are rebuilt.</summary>
    public void OnLanguageChanged() => Replan();

    private async Task FindAsync()
    {
        var scope = _scope();
        if (scope is null)
        {
            ProgressText = Loc.T("DupNoScan");
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        _cts = new CancellationTokenSource();
        _groups = new List<DuplicateGroup>();
        Replan();

        var culture = Loc.Instance.Culture;
        var network = NetworkPaths.IsUnc(scope.FullPath) || NetworkPaths.IsNetworkDrive(scope.FullPath);
        IHashCache? cache = null;
        try
        {
            cache = CacheFactory();
        }
        catch (Exception)
        {
            // The cache only saves time.
        }

        var options = new DuplicateFinderOptions
        {
            MinSize = MinSizes[Math.Clamp(_minSizeIndex, 0, MinSizes.Length - 1)],
            Algorithm = _algorithmIndex == 1 ? HashKind.Sha256 : HashKind.XxHash128,
            MaxDegreeOfParallelism = network ? 3 : Math.Clamp(Environment.ProcessorCount, 2, 8),
            Cache = cache,
        };
        var progress = new Progress<DuplicateProgress>(p => ProgressText = Describe(p, culture));

        try
        {
            var result = await DuplicateFinder.FindAsync(Analyzer.Files(scope), options, progress, _cts.Token);
            if (result.Cancelled)
            {
                ProgressText = Loc.T("DupCancelled");
                return;
            }

            _groups = result.Groups.ToList();
            Replan();

            var text = _groups.Count == 0 ? Loc.T("DupNone") : string.Empty;
            if (result.Errors.Count > 0)
            {
                text = (text + " " + string.Format(culture, Loc.T("DupErrors"), result.Errors.Count.ToString("N0", culture))).Trim();
            }

            ProgressText = text;
        }
        catch (Exception ex)
        {
            ProgressText = ex.Message;
        }
        finally
        {
            (cache as IDisposable)?.Dispose();
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
        }
    }

    private static string Describe(DuplicateProgress p, CultureInfo culture)
    {
        switch (p.Stage)
        {
            case DuplicateStage.Grouping:
                return Loc.T("DupStageGroup");
            case DuplicateStage.PartialHash:
                return Format(Loc.T("DupStagePartial"));
            default:
                return Format(Loc.T("DupStageFull"));
        }

        string Format(string stage) =>
            $"{stage}: {p.Done.ToString("N0", culture)} / {p.Total.ToString("N0", culture)} {Loc.T("Files")} · " +
            $"{SizeFormatter.Format(p.BytesRead, culture)} {Loc.T("DupRead")}";
    }

    /// <summary>Recalculates which copies stay and which go, and rebuilds the table. Cheap; touches no file.</summary>
    private void Replan()
    {
        var options = new CleanupOptions
        {
            Rule = (KeepRule)Math.Clamp(_ruleIndex, 0, 3),
            PreferredFolder = _preferredFolder,
            ProtectedFolders = ProtectedPaths.Default(),
        };
        _plan = CleanupPlanner.Plan(_groups, options);

        var culture = Loc.Instance.Culture;
        var actionByGroup = new Dictionary<DuplicateGroup, CleanupAction>(ReferenceEqualityComparer.Instance);
        foreach (var action in _plan.Actions)
        {
            actionByGroup[action.Group] = action;
        }

        var reasonByGroup = new Dictionary<DuplicateGroup, SkipReason>(ReferenceEqualityComparer.Instance);
        foreach (var skipped in _plan.Skipped)
        {
            reasonByGroup[skipped.Group] = skipped.Reason;
        }

        var rows = new List<DuplicateRow>();
        for (var i = 0; i < _groups.Count; i++)
        {
            var group = _groups[i];
            var number = i + 1;
            if (actionByGroup.TryGetValue(group, out var action))
            {
                rows.Add(new DuplicateRow(number, action.Keep, DuplicateAction.Keep, culture));
                rows.AddRange(action.Untouched.Select(n => new DuplicateRow(number, n, DuplicateAction.Protected, culture)));
                rows.AddRange(action.Delete.Select(n => new DuplicateRow(number, n, DuplicateAction.Delete, culture)));
            }
            else
            {
                var reasonKey = reasonByGroup.TryGetValue(group, out var reason)
                    ? reason == SkipReason.AllCopiesProtected ? "DupReasonProtected" : "DupReasonNoPreferred"
                    : null;
                rows.AddRange(group.Files.Select(n => new DuplicateRow(number, n, DuplicateAction.Skipped, culture, reasonKey)));
            }
        }

        Rows = rows;
        HasResults = _groups.Count > 0;
        Summary = _groups.Count == 0
            ? string.Empty
            : string.Format(
                  culture,
                  Loc.T("DupSummary"),
                  _groups.Count.ToString("N0", culture),
                  _plan.FilesToDelete.ToString("N0", culture),
                  SizeFormatter.Format(_plan.BytesToFree, culture))
              + (_plan.Skipped.Count > 0
                  ? string.Format(culture, Loc.T("DupSummarySkipped"), _plan.Skipped.Count.ToString("N0", culture))
                  : string.Empty);
        Raise(nameof(Plan));
        Raise(nameof(CanCleanup));
    }

    private async Task CleanupAsync()
    {
        if (_plan is not { FilesToDelete: > 0 } plan || IsBusy)
        {
            return;
        }

        var culture = Loc.Instance.Culture;
        var recycle = !PermanentDelete;
        var count = plan.FilesToDelete.ToString("N0", culture);
        var size = SizeFormatter.Format(plan.BytesToFree, culture);
        var title = Loc.T("DupCleanup");

        var text = string.Format(culture, Loc.T(recycle ? "DupConfirmRecycle" : "DupConfirmPermanent"), count, size);
        if (recycle)
        {
            var onNetwork = plan.Actions.SelectMany(a => a.Delete)
                .Count(n => NetworkPaths.IsUnc(n.FullPath) || NetworkPaths.IsNetworkDrive(n.FullPath));
            if (onNetwork > 0)
            {
                text += "\n\n" + string.Format(culture, Loc.T("DupNetworkNote"), onNetwork.ToString("N0", culture));
            }
        }

        if (!Confirm(text, title))
        {
            return;
        }

        if (!recycle && !Confirm(Loc.T("DupConfirmPermanent2"), title))
        {
            return;
        }

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var progress = new Progress<CleanupProgress>(p =>
            ProgressText = $"{title} {p.Done.ToString("N0", culture)} / {p.Total.ToString("N0", culture)} · {p.Current}");

        CleanupReport report;
        try
        {
            var executor = new CleanupExecutor(new WindowsFileRemover());
            report = await Task.Run(() => executor.Execute(plan, recycle, progress, token));
        }
        catch (Exception ex)
        {
            ProgressText = ex.Message;
            _setStatus(ex.Message);
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
            return;
        }

        try
        {
            LastReport = report;
            LastLogPath = WriteLog(report, culture);

            var removed = report.RemovedNodes;
            if (removed.Count > 0)
            {
                _filesRemoved(removed);
                var gone = removed.ToHashSet();
                _groups = _groups
                    .Select(g => g with { Files = g.Files.Where(f => !gone.Contains(f)).ToList() })
                    .Where(g => g.Files.Count >= 2)
                    .ToList();
            }

            Replan();

            var message = string.Format(
                culture,
                Loc.T("DupReport"),
                report.DeletedCount.ToString("N0", culture),
                SizeFormatter.Format(report.FreedBytes, culture),
                report.SkippedCount.ToString("N0", culture),
                report.FailedCount.ToString("N0", culture),
                LastLogPath ?? "-");
            if (report.Cancelled)
            {
                message += Loc.T("DupReportCancelled");
            }

            ProgressText = message;
            _setStatus(message);

            var problems = report.Entries.Where(e => e.Outcome == CleanupOutcome.Failed).Take(8).ToList();
            if (problems.Count > 0)
            {
                var details = string.Join("\n", problems.Select(e => $"• {e.Path}\n   {e.Message}"));
                Notify($"{Loc.T("DupFailures")}\n\n{details}\n\n{message}", title);
            }
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
        }
    }

    private string? WriteLog(CleanupReport report, CultureInfo culture)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var path = Path.Combine(LogDirectory, $"cleanup-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            CleanupLog.Export(path, report, Spaceman.Core.Export.CsvExporter.ListSeparator(culture));
            return path;
        }
        catch (Exception)
        {
            return null; // not being able to write the log must not hide the result of the cleanup
        }
    }

    private void BrowseFolder()
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() == true)
        {
            PreferredFolder = dialog.FolderName;
        }
    }
}
