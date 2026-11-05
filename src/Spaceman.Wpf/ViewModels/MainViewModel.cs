using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Spaceman.Core.Analysis;
using Spaceman.Core.Export;
using Spaceman.Core.Model;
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
    private bool _includeFilesInExport;
    private bool _selectingFromTreemap;
    private int _languageIndex;
    private int _errorCount;
    private int _colorModeIndex;
    private Node? _treemapRoot;
    private Node? _selectedNode;
    private Node? _hoveredNode;

    public MainViewModel()
    {
        Loc.Instance.Language = _settings.Language;
        _languageIndex = Loc.Instance.Language == "en" ? 1 : 0;

        Drives = new ObservableCollection<string>(
            DriveInfo.GetDrives()
                .Where(d => d.DriveType is DriveType.Fixed or DriveType.Network or DriveType.Removable)
                .Select(d => d.Name));
        _scanPath = _settings.LastPath ?? Drives.FirstOrDefault() ?? @"C:\";
        _statusText = Loc.T("Ready");

        Analysis = new AnalysisViewModel();
        UpdateLegend();

        Loc.Instance.PropertyChanged += (_, _) =>
        {
            foreach (var item in Legend)
            {
                item.Refresh();
            }

            Raise(nameof(ErrorsButtonText));
            Analysis.Refresh(); // list texts (dates, names of age classes, ...) depend on the language
        };

        ScanCommand = new RelayCommand(async _ => await ScanAsync(), _ => !IsScanning);
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsScanning);
        BrowseCommand = new RelayCommand(_ => Browse(), _ => !IsScanning);
        ExportCsvCommand = new RelayCommand(_ => ExportCsv(), _ => TreemapRoot is not null && !IsScanning);
        SaveScanCommand = new RelayCommand(async _ => await SaveScanAsync(), _ => _result is not null && !IsScanning);
        LoadScanCommand = new RelayCommand(async _ => await LoadScanAsync(), _ => !IsScanning);
        UpCommand = new RelayCommand(_ => GoUp(), _ => TreemapRoot?.Parent is not null);
        ShowErrorsCommand = new RelayCommand(_ => ShowErrors(), _ => _errorCount > 0);
        ExportListCommand = new RelayCommand(_ => ExportList(), _ => TreemapRoot is not null && !IsScanning);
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

    public AnalysisViewModel Analysis { get; }

    /// <summary>0 = color treemap by file type, 1 = by age.</summary>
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

    public TreemapColorMode ColorMode => _colorModeIndex == 1 ? TreemapColorMode.Age : TreemapColorMode.Type;

    public string ScanPath
    {
        get => _scanPath;
        set => Set(ref _scanPath, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set => Set(ref _isScanning, value);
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

        IsScanning = true;
        _cts = new CancellationTokenSource();
        var culture = Loc.Instance.Culture;
        StatusText = Loc.T("Scanning");

        var progress = new Progress<ScanProgress>(p =>
            StatusText = $"{Loc.T("Scanning")} {p.Files.ToString("N0", culture)} {Loc.T("Files")} · " +
                         $"{SizeFormatter.Format(p.Bytes, culture)} · {p.CurrentDirectory}");

        try
        {
            var result = await new DiskScanner().ScanAsync(path, null, progress, _cts.Token);
            SetResult(result);
            _settings.LastPath = path;
            _settings.Save();
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally
        {
            IsScanning = false;
            _cts?.Dispose();
            _cts = null;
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
        Analysis.SetContext(root, root);

        var c = Loc.Instance.Culture;
        var headline = result.Cancelled ? Loc.T("ScanCancelled") : Loc.T("ScanDone");
        StatusText = $"{headline}: {root.FileCount.ToString("N0", c)} {Loc.T("Files")}, " +
                     $"{root.DirectoryCount.ToString("N0", c)} {Loc.T("Folders")}, " +
                     $"{SizeFormatter.Format(root.Size, c)} · {result.Duration.TotalSeconds.ToString("0.0", c)} s";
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
            MessageBox.Show(ex.Message, Loc.T("ExportList"), MessageBoxButton.OK, MessageBoxImage.Error);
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
            MessageBox.Show(ex.Message, Loc.T("ExportCsv"), MessageBoxButton.OK, MessageBoxImage.Error);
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
            MessageBox.Show(ex.Message, Loc.T("SaveScan"), MessageBoxButton.OK, MessageBoxImage.Error);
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
            MessageBox.Show(ex.Message, Loc.T("LoadScan"), MessageBoxButton.OK, MessageBoxImage.Error);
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
