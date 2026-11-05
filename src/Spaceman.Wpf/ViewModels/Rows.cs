using System.Globalization;
using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;
using Spaceman.Core.Util;
using Spaceman.Wpf.Localization;

namespace Spaceman.Wpf.ViewModels;

/// <summary>Anything that points to a file or folder; lets context-menu commands work on tree rows and list rows alike.</summary>
public interface INodeItem
{
    Node? Node { get; }
}

/// <summary>A row of the "largest files" / "old files" lists.</summary>
public sealed class FileRow : INodeItem
{
    public FileRow(Node node, AgeBasis basis, CultureInfo culture, IReadOnlyList<OwnerInfo> owners)
    {
        Node = node;
        SizeBytes = node.Size;
        SizeText = SizeFormatter.Format(node.Size, culture);
        Date = Analyzer.DateOf(node, basis);
        DateText = Analyzer.IsUnknownDate(Date) ? string.Empty : Date.ToLocalTime().ToString("g", culture);
        Folder = node.Parent?.FullPath ?? string.Empty;
        OwnerText = node.OwnerId >= 0 && node.OwnerId < owners.Count ? owners[node.OwnerId].Name : string.Empty;
    }

    public Node? Node { get; }

    public string Name => Node!.Name;

    public long SizeBytes { get; }

    public string SizeText { get; }

    public DateTime Date { get; }

    public string DateText { get; }

    public string Folder { get; }

    /// <summary>Name of the file's owner; empty if owners were not read or the owner is unknown.</summary>
    public string OwnerText { get; }
}

/// <summary>A row of the file-type table.</summary>
public sealed class TypeRow
{
    public TypeRow(TypeStat stat, long totalSize, CultureInfo culture)
    {
        Stat = stat;
        ExtensionText = stat.Extension.Length == 0 ? Loc.T("NoExtension") : stat.Extension;
        CategoryText = Loc.T("Cat" + stat.Category);
        CountText = stat.Count.ToString("N0", culture);
        SizeText = SizeFormatter.Format(stat.Size, culture);
        Percent = totalSize > 0 ? 100.0 * stat.Size / totalSize : 0;
        PercentText = Percent.ToString("0.0", culture) + " %";
    }

    public TypeStat Stat { get; }

    public string ExtensionText { get; }

    public string CategoryText { get; }

    public string CountText { get; }

    public long SizeBytes => Stat.Size;

    public long Count => Stat.Count;

    public string SizeText { get; }

    public double Percent { get; }

    public string PercentText { get; }
}

/// <summary>A row of the age table.</summary>
public sealed class AgeRow
{
    public AgeRow(AgeStat stat, long totalSize, CultureInfo culture)
    {
        Stat = stat;
        Label = Loc.T("Age" + stat.Bucket);
        CountText = stat.Count.ToString("N0", culture);
        SizeText = SizeFormatter.Format(stat.Size, culture);
        Percent = totalSize > 0 ? 100.0 * stat.Size / totalSize : 0;
        PercentText = Percent.ToString("0.0", culture) + " %";
    }

    public AgeStat Stat { get; }

    public string Label { get; }

    public string CountText { get; }

    public long SizeBytes => Stat.Size;

    public long Count => Stat.Count;

    public string SizeText { get; }

    public double Percent { get; }

    public string PercentText { get; }
}

/// <summary>A row of the owner table.</summary>
public sealed class OwnerRow
{
    public OwnerRow(OwnerStat stat, IReadOnlyList<OwnerInfo> owners, long totalSize, CultureInfo culture)
    {
        Stat = stat;
        Name = stat.OwnerId >= 0 && stat.OwnerId < owners.Count ? owners[stat.OwnerId].Name : Loc.T("OwnerUnknown");
        CountText = stat.Count.ToString("N0", culture);
        SizeText = SizeFormatter.Format(stat.Size, culture);
        Percent = totalSize > 0 ? 100.0 * stat.Size / totalSize : 0;
        PercentText = Percent.ToString("0.0", culture) + " %";
    }

    public OwnerStat Stat { get; }

    public string Name { get; }

    public string CountText { get; }

    public long SizeBytes => Stat.Size;

    public long Count => Stat.Count;

    public string SizeText { get; }

    public double Percent { get; }

    public string PercentText { get; }
}

public enum DuplicateAction
{
    /// <summary>This copy stays.</summary>
    Keep,

    /// <summary>This copy is planned for deletion.</summary>
    Delete,

    /// <summary>This copy stays because it lies in a protected folder.</summary>
    Protected,

    /// <summary>The group is left untouched (see the tooltip for the reason).</summary>
    Skipped,
}

/// <summary>A row of the duplicates table: one file of a group of identical files, with what would happen to it.</summary>
public sealed class DuplicateRow : INodeItem
{
    public DuplicateRow(int groupNumber, Node node, DuplicateAction action, CultureInfo culture, string? reasonKey = null)
    {
        GroupNumber = groupNumber;
        Node = node;
        Action = action;
        ActionText = Loc.T("Dup" + action);
        SizeBytes = node.Size;
        SizeText = SizeFormatter.Format(node.Size, culture);
        Date = node.Modified;
        DateText = Analyzer.IsUnknownDate(node.Modified) ? string.Empty : node.Modified.ToLocalTime().ToString("g", culture);
        Folder = node.Parent?.FullPath ?? string.Empty;
        AlternateGroup = groupNumber % 2 == 0;
        ReasonText = reasonKey is null ? null : Loc.T(reasonKey);
    }

    public Node? Node { get; }

    public int GroupNumber { get; }

    public DuplicateAction Action { get; }

    public string ActionText { get; }

    public string Name => Node!.Name;

    public string Folder { get; }

    public long SizeBytes { get; }

    public string SizeText { get; }

    public DateTime Date { get; }

    public string DateText { get; }

    /// <summary>Every second group gets a light background so the groups can be told apart.</summary>
    public bool AlternateGroup { get; }

    public string? ReasonText { get; }
}
