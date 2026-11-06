using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Export;
using Spaceman.Core.Model;
using Spaceman.Core.Network;
using Spaceman.Core.Reporting;
using Spaceman.Core.Scanning.Mft;
using Spaceman.Core.Scanning;
using Spaceman.Core.Storage;
using Spaceman.Core.Util;
using Spaceman.Wpf.Controls;
using Spaceman.Wpf.Localization;
using Spaceman.Wpf.Services;

namespace Spaceman.Wpf.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private readonly AppSettings _settings = AppSettings.Load();
    private CancellationTokenSource? _cts;
    private ScanResult? _result;
    private string _scanPath;
    private string _statusText;
    private bool _isScanning;
    private bool _isScanRunning;
    private string _scanCounterText = string.Empty;
    private IReadOnlyList<Node> _sweptNodes = Array.Empty<Node>();
    private bool _includeFilesInExport;
    private bool _selectingFromTreemap;
    private int _languageIndex;
    private int _errorCount;
    private int _colorModeIndex;
    private bool _readOwners;
    private bool _useMft;
    private int _treemapRevision;
    private string? _netUser;
    private string? _netPassword; // only kept in memory for this session, never saved
    private Node? _treemapRoot;
    private Node? _selectedNode;
    private Node? _hoveredNode;

    public MainViewModel()
    {
        Loc.Instance.Language = _settings.Language;
        _languageIndex = Loc.Instance.Language == "en" ? 1 : 0;
        _readOwners = _settings.ReadOwners;
        _useMft = _settings.UseMft;

        Drives = new ObservableCollection<string>(
            DriveInfo.GetDrives()
                .Where(d => d.DriveType is DriveType.Fixed or DriveType.Network or DriveType.Removable)
                .Select(d => d.Name));
        _scanPath = _settings.LastPath ?? Drives.FirstOrDefault() ?? @"C:\";
        _statusText = Loc.T("Ready");

        Analysis = new AnalysisViewModel();
        Duplicates = new DuplicatesViewModel(
            () => Analysis.CurrentScope,
            OnFilesRemoved,
            text => StatusText = text,
            () => !IsScanning);
        IsElevated = DetectElevation();
        NodeActions.DeleteHandler = (files, recycle) => _ = ConfirmAndDeleteAsync(files, recycle);
        NodeActions.IsBusy = () => IsScanning || Duplicates.IsBusy;
        UpdateLegend();

        Loc.Instance.PropertyChanged += (_, _) =>
        {
            foreach (var item in Legend)
            {
                item.Refresh();
            }

            Raise(nameof(ErrorsButtonText));
            Raise(nameof(SignInText));
            Analysis.OnLanguageChanged(); // list texts (dates, names of age classes, owner filter, ...) depend on the language
            Duplicates.OnLanguageChanged();
        };

        Analysis.OwnerPaletteChanged += (_, _) =>
        {
            if (_colorModeIndex == 2)
            {
                UpdateLegend();
            }
        };

        ScanCommand = new RelayCommand(async _ => await ScanAsync(), _ => !IsScanning && !Duplicates.IsBusy);
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsScanning);
        BrowseCommand = new RelayCommand(_ => Browse(), _ => !IsScanning);
        ExportCsvCommand = new RelayCommand(_ => ExportCsv(), _ => TreemapRoot is not null && !IsScanning);
        SaveScanCommand = new RelayCommand(async _ => await SaveScanAsync(), _ => _result is not null && !IsScanning);
        LoadScanCommand = new RelayCommand(async _ => await LoadScanAsync(), _ => !IsScanning && !Duplicates.IsBusy);
        UpCommand = new RelayCommand(_ => GoUp(), _ => TreemapRoot?.Parent is not null);
        ShowErrorsCommand = new RelayCommand(_ => ShowErrors(), _ => _errorCount > 0);
        ExportListCommand = new RelayCommand(_ => ExportList(), _ => TreemapRoot is not null && !IsScanning);
        SignInCommand = new RelayCommand(_ => SignIn(), _ => !IsScanning);
        SharesCommand = new RelayCommand(_ => ShowShares(null), _ => !IsScanning);
        RestartAsAdminCommand = new RelayCommand(_ => RestartAsAdmin(), _ => !IsElevated && !IsScanning && !Duplicates.IsBusy);
        ExportReportCommand = new RelayCommand(async _ => await ExportReportAsync(), _ => TreemapRoot is not null && !IsScanning && !Duplicates.IsBusy);
        LanguageCommand = new RelayCommand(parameter => LanguageIndex = parameter as string == "en" ? 1 : 0);
    }

    public ObservableCollection<string> Drives { get; }

    public ObservableCollection<NodeViewModel> TreeRoots { get; } = new();

    public ObservableCollection<LegendItem> Legend { get; } = new();

    public ICommand ScanCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand SaveScanCommand { get; }
    public ICommand LoadScanCommand { get; }
    public ICommand UpCommand { get; }
    public ICommand ShowErrorsCommand { get; }
    public ICommand ExportListCommand { get; }
    public ICommand SignInCommand { get; }
    public ICommand SharesCommand { get; }
    public ICommand RestartAsAdminCommand { get; }
    public ICommand ExportReportCommand { get; }

    /// <summary>Settings menu: switch the language (parameter "de" or "en").</summary>
    public ICommand LanguageCommand { get; }

    public bool IsGerman => _languageIndex == 0;

    public bool IsEnglish => _languageIndex == 1;

    public DuplicatesViewModel Duplicates { get; }

    /// <summary>True if Spaceman runs with administrator rights (needed to delete some files).</summary>
    public bool IsElevated { get; }

    /// <summary>Changes whenever the scanned tree was edited in place, so the treemap lays itself out again.</summary>
    public int TreemapRevision
    {
        get => _treemapRevision;
        private set => Set(ref _treemapRevision, value);
    }

    public AnalysisViewModel Analysis { get; }

    /// <summary>0 = color treemap by file type, 1 = by age, 2 = by owner.</summary>
    public int ColorModeIndex
    {
        get => _colorModeIndex;
        set
        {
            if (Set(ref _colorModeIndex, value))
            {
                Raise(nameof(ColorMode));
                UpdateLegend();
            }
        }
    }

    public TreemapColorMode ColorMode => _colorModeIndex switch
    {
        1 => TreemapColorMode.Age,
        2 => TreemapColorMode.Owner,
        _ => TreemapColorMode.Type,
    };

    /// <summary>Read the owner of every file while scanning (slower).</summary>
    public bool ReadOwners
    {
        get => _readOwners;
        set
        {
            if (Set(ref _readOwners, value))
            {
                _settings.ReadOwners = value;
                _settings.Save();
            }
        }
    }

    /// <summary>Try the fast scan via the NTFS master file table (needs administrator rights).</summary>
    public bool UseMft
    {
        get => _useMft;
        set
        {
            if (Set(ref _useMft, value))
            {
                _settings.UseMft = value;
                _settings.Save();
            }
        }
    }

    /// <summary>The scan that is currently shown (null before the first scan).</summary>
    public ScanResult? CurrentResult => _result;

    public bool HasCredentials => !string.IsNullOrEmpty(_netUser);

    public string SignInText => HasCredentials ? $"{Loc.T("SignedInAs")} {_netUser}" : Loc.T("SignIn");

    public string ScanPath
    {
        get => _scanPath;
        set => Set(ref _scanPath, value);
    }

    /// <summary>Busy (scan, delete, save, load, report): commands that change or read the tree are disabled.</summary>
    public bool IsScanning
    {
        get => _isScanning;
        private set => Set(ref _isScanning, value);
    }

    /// <summary>A scan is running right now (the spaceman flies over the map with his scanner).</summary>
    public bool IsScanRunning
    {
        get => _isScanRunning;
        private set => Set(ref _isScanRunning, value);
    }

    /// <summary>Short progress of the running scan, e.g. "12.345 files · 3.4 GB".</summary>
    public string ScanCounterText
    {
        get => _scanCounterText;
        private set => Set(ref _scanCounterText, value);
    }

    /// <summary>Files that were just removed from the tree; the treemap lets the spaceman sweep them away.</summary>
    public IReadOnlyList<Node> SweptNodes
    {
        get => _sweptNodes;
        private set => Set(ref _sweptNodes, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public bool IncludeFilesInExport
    {
        get => _includeFilesInExport;
        set => Set(ref _includeFilesInExport, value);
    }

    public int LanguageIndex
    {
        get => _languageIndex;
        set
        {
            if (Set(ref _languageIndex, value))
            {
                Raise(nameof(IsGerman));
                Raise(nameof(IsEnglish));
                Loc.Instance.Language = value == 1 ? "en" : "de";
                _settings.Language = Loc.Instance.Language;
                _settings.Save();
            }
        }
    }

    public Node? TreemapRoot
    {
        get => _treemapRoot;
        private set
        {
            if (Set(ref _treemapRoot, value))
            {
                Raise(nameof(HasMap));
                Raise(nameof(BreadcrumbText));
                Analysis.SetCurrent(value);
            }
        }
    }

    public Node? SelectedNode
    {
        get => _selectedNode;
        private set => Set(ref _selectedNode, value);
    }

    public Node? HoveredNode
    {
        get => _hoveredNode;
        set
        {
            if (Set(ref _hoveredNode, value))
            {
                Raise(nameof(HoverText));
            }
        }
    }

    /// <summary>The treemap has something to show (a scan was done or loaded).</summary>
    public bool HasMap => _treemapRoot is not null;

    public string BreadcrumbText => TreemapRoot?.FullPath ?? string.Empty;

    public string HoverText => HoveredNode is null
        ? string.Empty
        : $"{HoveredNode.FullPath}  —  {SizeFormatter.Format(HoveredNode.Size, Loc.Instance.Culture)}";

    public string ErrorsButtonText => $"{Loc.T("Errors")} ({_errorCount})";

    public int ErrorCount => _errorCount;

    private async Task ScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        var path = ScanPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusText = Loc.T("PathPlaceholderError");
            return;
        }

        // "\\server" alone cannot be scanned; offer the shares of that server instead.
        if (NetworkPaths.IsServerOnly(path))
        {
            StatusText = Loc.T("ServerOnlyHint");
            ShowShares(NetworkPaths.GetServer(path));
            return;
        }

        IsScanning = true;
        IsScanRunning = true;
        _cts = new CancellationTokenSource();
        var culture = Loc.Instance.Culture;
        StatusText = Loc.T("Scanning");
        ScanCounterText = string.Empty;

        var progress = new Progress<ScanProgress>(p =>
        {
            StatusText = DescribeProgress(p, culture);
            ScanCounterText = p.Phase == ScanPhase.ResolvingOwners
                ? Loc.T("ResolvingOwners")
                : $"{p.Files.ToString("N0", culture)} {Loc.T("Files")} · {SizeFormatter.Format(p.Bytes, culture)}";
        });

        NetworkConnection? connection = null;
        try
        {
            // With credentials, connect to the share first (like "net use"), and disconnect again afterwards.
            if (HasCredentials && NetworkPaths.GetShareRoot(path) is { } shareRoot)
            {
                StatusText = string.Format(culture, Loc.T("ConnectingTo"), shareRoot);
                var user = _netUser;
                var password = _netPassword;
                connection = await Task.Run(() => NetworkConnection.Connect(shareRoot, user, password));
            }

            var options = ScanOptions.ForPath(path, ReadOwners, UseMft);
            var result = await new DiskScanner().ScanAsync(path, options, progress, _cts.Token);
            SetResult(result);
            StatusText += DescribeMode(result);
            _settings.LastPath = path;
            _settings.Save();
        }
        catch (NetworkConnectionException ex)
        {
            var text = ex.ErrorCode == 1219 ? $"{ex.Message}{Environment.NewLine}{Loc.T("NetHint1219")}" : ex.Message;
            StatusText = text;
            SpaceMessageBox.Show(text, Loc.T("SignIn"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally
        {
            connection?.Dispose();
            IsScanRunning = false;
            IsScanning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    /// <summary>Tells whether the fast scan was used or, if it was requested, why not.</summary>
    private static string DescribeMode(ScanResult result)
    {
        if (result.Mode == ScanMode.Mft)
        {
            return " · " + Loc.T("ScanModeMft");
        }

        if (result.MftFallback is not { } reason)
        {
            return string.Empty;
        }

        var text = reason switch
        {
            MftFallbackReason.NotWindows => Loc.T("MftReasonNotWindows"),
            MftFallbackReason.NetworkPath => Loc.T("MftReasonNetworkPath"),
            MftFallbackReason.NotNtfs => Loc.T("MftReasonNotNtfs"),
            MftFallbackReason.NotElevated => Loc.T("MftReasonNotElevated"),
            MftFallbackReason.OwnersRequested => Loc.T("MftReasonOwners"),
            _ => result.MftFallbackDetail ?? string.Empty,
        };
        return " · " + string.Format(Loc.Instance.Culture, Loc.T("MftFallback"), text);
    }

    private static string DescribeProgress(ScanProgress p, CultureInfo culture)
    {
        if (p.Phase == ScanPhase.ResolvingOwners)
        {
            return Loc.T("ResolvingOwners");
        }

        var text = $"{Loc.T("Scanning")} {p.Files.ToString("N0", culture)} {Loc.T("Files")} · {SizeFormatter.Format(p.Bytes, culture)}";
        if (p.Retries > 0)
        {
            text += $" · {p.Retries.ToString("N0", culture)} {Loc.T("Retries")}";
        }

        return $"{text} · {p.CurrentDirectory}";
    }

    private static Window? OwnerWindow() => Application.Current?.MainWindow is { IsVisible: true } window ? window : null;

    private void SignIn()
    {
        var dialog = new CredentialsWindow(_netUser) { Owner = OwnerWindow() };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (dialog.SignedOut)
        {
            _netUser = null;
            _netPassword = null;
        }
        else if (!string.IsNullOrWhiteSpace(dialog.UserName))
        {
            _netUser = dialog.UserName;
            _netPassword = dialog.Password;
        }

        Raise(nameof(HasCredentials));
        Raise(nameof(SignInText));
    }

    private void ShowShares(string? server)
    {
        var start = server ?? NetworkPaths.GetServer(ScanPath) ?? string.Empty;
        var dialog = new SharesWindow(start, _netUser, _netPassword) { Owner = OwnerWindow() };
        if (dialog.ShowDialog() == true && dialog.SelectedPath is { } selected)
        {
            ScanPath = selected;
        }
    }

    private void SetResult(ScanResult result)
    {
        _result = result;
        _errorCount = result.Errors.Count;
        Raise(nameof(ErrorCount));
        Raise(nameof(ErrorsButtonText));

        var root = result.Root;
        TreeRoots.Clear();
        TreeRoots.Add(new NodeViewModel(root, root.Size, true, OnTreeSelected) { IsExpanded = true });

        SelectedNode = null;
        TreemapRoot = root;
        Analysis.SetContext(root, root, result.Owners);
        Duplicates.Clear();

        var c = Loc.Instance.Culture;
        var headline = result.Cancelled ? Loc.T("ScanCancelled") : Loc.T("ScanDone");
        StatusText = $"{headline}: {root.FileCount.ToString("N0", c)} {Loc.T("Files")}, " +
                     $"{root.DirectoryCount.ToString("N0", c)} {Loc.T("Folders")}, " +
                     $"{SizeFormatter.Format(root.Size, c)} · {result.Duration.TotalSeconds.ToString("0.0", c)} s";
        if (result.Retries > 0)
        {
            StatusText += $" · {result.Retries.ToString("N0", c)} {Loc.T("Retries")}";
        }
    }

    private void OnTreeSelected(Node node)
    {
        SelectedNode = node;
        if (_selectingFromTreemap)
        {
            return;
        }

        // Selecting a folder shows its content; selecting a file shows its folder with the file highlighted.
        TreemapRoot = node.IsDirectory ? node : node.Parent ?? node;
    }

    /// <summary>Shows a file or folder (e.g. from an analysis list) in the tree and the treemap.</summary>
    public void GoTo(Node node)
    {
        _selectingFromTreemap = true;
        try
        {
            TreemapRoot = node.IsDirectory ? node : node.Parent ?? node;
            SelectedNode = node;
            SelectInTree(node);
        }
        finally
        {
            _selectingFromTreemap = false;
        }
    }

    /// <summary>Files were deleted by the cleanup: remove them from the tree and refresh everything that shows sizes.</summary>
    private void OnFilesRemoved(IReadOnlyList<Node> nodes)
    {
        if (_result is null || TreeEditor.RemoveFiles(nodes) == 0)
        {
            return;
        }

        var root = _result.Root;
        var current = TreemapRoot ?? root;

        // Rebuild the folder tree with the new sizes, but keep the folders open that the user had opened.
        var expanded = new HashSet<Node> { root };
        foreach (var item in TreeRoots)
        {
            CollectExpanded(item, expanded);
        }

        TreeRoots.Clear();
        var rootItem = new NodeViewModel(root, root.Size, true, OnTreeSelected);
        TreeRoots.Add(rootItem);
        RestoreExpanded(rootItem, expanded);

        SweptNodes = nodes; // before the new layout: the treemap still knows where these files were
        TreemapRevision++;
        Analysis.SetContext(root, current, _result.Owners);
        GoTo(current);
    }

    private static void CollectExpanded(NodeViewModel item, HashSet<Node> expanded)
    {
        if (item.Node is null || !item.IsExpanded || item.Children is null)
        {
            return;
        }

        expanded.Add(item.Node);
        foreach (var child in item.Children)
        {
            CollectExpanded(child, expanded);
        }
    }

    private static void RestoreExpanded(NodeViewModel item, HashSet<Node> expanded)
    {
        if (item.Node is null || !expanded.Contains(item.Node))
        {
            return;
        }

        item.IsExpanded = true; // loads the children
        if (item.Children is null)
        {
            return;
        }

        foreach (var child in item.Children)
        {
            RestoreExpanded(child, expanded);
        }
    }

    /// <summary>Asks a yes/no question (text, title). Replaceable, so tests do not open dialogs.</summary>
    public Func<string, string, bool> Confirm { get; set; } = (text, title) =>
        SpaceMessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>Shows information (text, title). Replaceable, so tests do not open dialogs.</summary>
    public Action<string, string> Notify { get; set; } = (text, title) =>
        SpaceMessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>Folder for the logs of deletions.</summary>
    public string LogDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spaceman", "logs");

    /// <summary>Path of the log written by the most recent deletion by hand.</summary>
    public string? LastDeletionLog { get; private set; }

    /// <summary>The context menu asked to delete files: show what is about to happen, and delete if the user agrees.</summary>
    private async Task ConfirmAndDeleteAsync(IReadOnlyList<Node> files, bool recycle)
    {
        var culture = Loc.Instance.Culture;
        var title = Loc.T(recycle ? "MenuDelete" : "MenuDeletePermanent");

        if (recycle && files.Any(f => NetworkPaths.IsUnc(f.FullPath) || NetworkPaths.IsNetworkDrive(f.FullPath)))
        {
            Notify(Loc.T("DelNoRecycleNetwork"), title);
            return;
        }

        var what = files.Count == 1
            ? files[0].FullPath
            : string.Format(culture, Loc.T("DelManyFiles"), files.Count.ToString("N0", culture));
        var text = string.Format(
            culture, Loc.T(recycle ? "DelConfirmRecycle" : "DelConfirmPermanent"), what, SizeFormatter.Format(files.Sum(f => f.Size), culture));

        var protectedFolders = ProtectedPaths.Default();
        if (files.Any(f => ProtectedPaths.IsProtected(f.FullPath, f.Attributes, protectedFolders)))
        {
            text += "\n\n" + Loc.T("DelProtectedWarning");
        }

        if (!Confirm(text, title))
        {
            return;
        }

        try
        {
            await DeleteFilesAsync(files, recycle);
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
            Notify(ex.Message, title);
        }
    }

    /// <summary>
    /// Deletes files (the caller has already asked the user) and updates the tree, the lists and the duplicate groups.
    /// Writes a log of what happened.
    /// </summary>
    public async Task DeleteFilesAsync(IReadOnlyList<Node> files, bool toRecycleBin)
    {
        if (_result is null || files.Count == 0)
        {
            return;
        }

        IsScanning = true; // keeps the other commands from changing the tree meanwhile
        var startCulture = Loc.Instance.Culture;
        StatusText = string.Format(startCulture, Loc.T("Deleting"), files.Count.ToString("N0", startCulture));
        CleanupReport report;
        try
        {
            var remover = new WindowsFileRemover();
            report = await Task.Run(() => ManualDeletion.Delete(files, toRecycleBin, remover));
        }
        finally
        {
            IsScanning = false;
        }

        var gone = report.GoneNodes;
        if (gone.Count > 0)
        {
            Duplicates.RemoveFiles(gone);
            OnFilesRemoved(gone);
        }

        var culture = Loc.Instance.Culture;
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var log = Path.Combine(LogDirectory, $"delete-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            CleanupLog.Export(log, report, CsvExporter.ListSeparator(culture));
            LastDeletionLog = log;
        }
        catch (Exception)
        {
            LastDeletionLog = null; // a missing log must not hide the result
        }

        StatusText = string.Format(
            culture, Loc.T("DelDone"), report.DeletedCount.ToString("N0", culture), SizeFormatter.Format(report.FreedBytes, culture));

        var failures = report.Entries.Where(e => e.Outcome == CleanupOutcome.Failed).ToList();
        if (failures.Count > 0)
        {
            var details = string.Join("\n", failures.Take(8).Select(e => $"• {e.Path}\n   {e.Message}"));
            var hint = IsElevated ? string.Empty : "\n\n" + Loc.T("DelAdminHint");
            Notify($"{Loc.T("DupFailures")}\n\n{details}{hint}", Loc.T("MenuDelete"));
        }
    }

    /// <summary>Asks for a file name and writes the report as Excel (.xlsx) or PDF (.pdf), depending on the chosen type.</summary>
    private async Task ExportReportAsync()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Excel (*.xlsx)|*.xlsx|PDF (*.pdf)|*.pdf",
            FileName = "spaceman-report",
            AddExtension = true,
            DefaultExt = ".xlsx",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await ExportReportAsync(dialog.FileName);
        }
        catch (Exception ex)
        {
            StatusText = $"{Loc.T("ReportFailed")}: {ex.Message}";
            SpaceMessageBox.Show(ex.Message, Loc.T("ReportFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Writes a report with the scope and filters currently set in the analysis tabs, the current treemap picture and,
    /// if a duplicate search was done, the duplicates. The format follows the file extension (.pdf, otherwise Excel).
    /// Throws if the report cannot be written.
    /// </summary>
    public async Task ExportReportAsync(string path)
    {
        var scan = _result;
        if (scan is null || Analysis.CreateReportInput() is not { } input)
        {
            return;
        }

        var culture = Loc.Instance.Culture;
        byte[]? picture = null;
        try
        {
            if (TreemapRoot is { } shown)
            {
                picture = TreemapImage.RenderPng(shown, 1600, 900, ColorMode, Analysis.AgeBasis, Analysis.OwnerBrushes);
            }
        }
        catch (Exception)
        {
            // The report is still useful without the picture.
        }

        var groups = Duplicates.Groups;
        var plan = Duplicates.Plan;
        IsScanning = true; // keeps the other commands from changing the tree while it is being read
        try
        {
            await Task.Run(() =>
            {
                var options = new ReportOptions
                {
                    Scope = input.Scope,
                    Source = scan.Source,
                    ScannedAtUtc = scan.StartedUtc,
                    ScanDuration = scan.Duration,
                    ErrorCount = scan.Errors.Count,
                    Filter = input.Filter,
                    FilterDescription = input.FilterDescription,
                    AgeBasis = input.AgeBasis,
                    OlderThanUtc = input.OlderThanUtc,
                    TopCount = input.TopCount,
                    Owners = input.Owners,
                    DuplicateGroups = groups,
                    DuplicatePlan = plan,
                    TreemapPng = picture,
                    Culture = culture,
                };
                var data = ReportBuilder.Build(options, Loc.T);
                if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    PdfExporter.Export(path, data);
                }
                else
                {
                    ExcelExporter.Export(path, data);
                }
            });
            StatusText = $"{Loc.T("ReportDone")}: {path}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    private static bool DetectElevation()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Starts Spaceman again with administrator rights (Windows asks for confirmation) and closes this instance.</summary>
    private void RestartAsAdmin()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe))
            {
                return;
            }

            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
            Application.Current?.Shutdown();
        }
        catch (Win32Exception)
        {
            // The user declined the Windows confirmation: stay as we are.
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
    }

    private void UpdateLegend()
    {
        Legend.Clear();
        if (_colorModeIndex == 1)
        {
            foreach (var bucket in Enum.GetValues<AgeBucket>())
            {
                Legend.Add(new LegendItem("Age" + bucket, CategoryColors.ForAge(bucket)));
            }
        }
        else if (_colorModeIndex == 2)
        {
            if (!Analysis.HasOwners)
            {
                Legend.Add(new LegendItem("NoOwnerData", CategoryColors.OwnerOther));
            }

            foreach (var entry in Analysis.OwnerLegend)
            {
                Legend.Add(entry.Name is null
                    ? new LegendItem("OwnerLegendOthers", entry.Brush)
                    : LegendItem.Literal(entry.Name, entry.Brush));
            }
        }
        else
        {
            foreach (var category in Enum.GetValues<FileCategory>())
            {
                Legend.Add(new LegendItem("Cat" + category, CategoryColors.For(category)));
            }
        }

        Legend.Add(new LegendItem("CatFolder", CategoryColors.Folder));
    }

    private void ExportList()
    {
        var export = Analysis.BuildExport();
        if (export is null)
        {
            return;
        }

        var (fileName, headers, rows) = export.Value;
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = fileName,
            DefaultExt = ".csv",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            CsvTable.Export(dialog.FileName, headers, rows, CsvExporter.ListSeparator(Loc.Instance.Culture));
            StatusText = $"{Loc.T("ExportDone")}: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
            SpaceMessageBox.Show(ex.Message, Loc.T("ExportList"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Called by the treemap: single click selects the clicked rectangle in the tree.</summary>
    public void OnTreemapClicked(Node node)
    {
        _selectingFromTreemap = true;
        try
        {
            SelectedNode = node;
            SelectInTree(node);
        }
        finally
        {
            _selectingFromTreemap = false;
        }
    }

    /// <summary>Called by the treemap: double click opens a folder.</summary>
    public void OnTreemapActivated(Node node)
    {
        if (!node.IsDirectory)
        {
            return;
        }

        _selectingFromTreemap = true;
        try
        {
            TreemapRoot = node;
            SelectedNode = node;
            SelectInTree(node);
        }
        finally
        {
            _selectingFromTreemap = false;
        }
    }

    private void GoUp()
    {
        var parent = TreemapRoot?.Parent;
        if (parent is null)
        {
            return;
        }

        _selectingFromTreemap = true;
        try
        {
            TreemapRoot = parent;
            SelectedNode = parent;
            SelectInTree(parent);
        }
        finally
        {
            _selectingFromTreemap = false;
        }
    }

    private void SelectInTree(Node target)
    {
        if (TreeRoots.Count == 0)
        {
            return;
        }

        var chain = new List<Node>();
        for (var n = target; n is not null; n = n.Parent)
        {
            chain.Add(n);
        }

        chain.Reverse();

        var vm = TreeRoots[0];
        if (!ReferenceEquals(vm.Node, chain[0]))
        {
            return;
        }

        for (var i = 1; i < chain.Count; i++)
        {
            vm.IsExpanded = true;
            var next = vm.Children?.FirstOrDefault(c => ReferenceEquals(c.Node, chain[i]));
            if (next is null)
            {
                break;
            }

            vm = next;
        }

        vm.IsSelected = true;
    }

    private void Browse()
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() == true)
        {
            ScanPath = dialog.FolderName;
        }
    }

    private void ExportCsv()
    {
        if (TreemapRoot is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = "spaceman-export.csv",
            DefaultExt = ".csv",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            CsvExporter.Export(TreemapRoot, dialog.FileName, new CsvExportOptions
            {
                IncludeFiles = IncludeFilesInExport,
                Culture = Loc.Instance.Culture,
                Headers = new[]
                {
                    Loc.T("Path"), Loc.T("Type"), Loc.T("SizeBytes"), Loc.T("Size"),
                    Loc.T("Files"), Loc.T("Folders"), Loc.T("ModifiedCol"),
                },
                FolderLabel = Loc.T("Folder"),
                FileLabel = Loc.T("File"),
            });
            StatusText = $"{Loc.T("ExportDone")}: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
            SpaceMessageBox.Show(ex.Message, Loc.T("ExportCsv"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task SaveScanAsync()
    {
        if (_result is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "Spaceman (*.spaceman)|*.spaceman",
            FileName = "scan.spaceman",
            DefaultExt = ".spaceman",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var result = _result;
        IsScanning = true;
        try
        {
            await Task.Run(() => ScanStore.Save(dialog.FileName, result));
            StatusText = $"{Loc.T("SaveDone")}: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
            SpaceMessageBox.Show(ex.Message, Loc.T("SaveScan"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async Task LoadScanAsync()
    {
        var dialog = new OpenFileDialog { Filter = "Spaceman (*.spaceman)|*.spaceman" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsScanning = true;
        try
        {
            var result = await Task.Run(() => ScanStore.Load(dialog.FileName));
            SetResult(result);
            ScanPath = result.Source;
            StatusText = $"{Loc.T("LoadDone")}: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
            SpaceMessageBox.Show(ex.Message, Loc.T("LoadScan"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsScanning = false;
        }
    }

    private void ShowErrors()
    {
        if (_result is null)
        {
            return;
        }

        new ErrorsWindow(_result.Errors) { Owner = Application.Current.MainWindow }.Show();
    }
}
