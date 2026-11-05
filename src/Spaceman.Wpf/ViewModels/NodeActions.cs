using System.Collections;
using Spaceman.Core.Model;

namespace Spaceman.Wpf.ViewModels;

/// <summary>
/// Connects the context menus (which are created from XAML and can only use static commands) with the main view model:
/// the menus pass the selected rows, the main view model asks for confirmation and deletes.
/// </summary>
public static class NodeActions
{
    /// <summary>Set by the main view model. Receives the files and whether they go to the recycle bin.</summary>
    public static Action<IReadOnlyList<Node>, bool>? DeleteHandler { get; set; }

    /// <summary>Set by the main view model: true while something is running that must not be disturbed.</summary>
    public static Func<bool> IsBusy { get; set; } = () => false;

    /// <summary>The single file or folder in a menu parameter: a row, or a node itself. Null if there is none.</summary>
    public static Node? NodeFrom(object? parameter) => parameter switch
    {
        INodeItem { Node: { } node } => node,
        Node node => node,
        _ => null,
    };

    /// <summary>The files in a menu parameter: one row, or a list of selected rows. Folders are left out.</summary>
    public static IReadOnlyList<Node> FilesFrom(object? parameter)
    {
        switch (parameter)
        {
            case INodeItem { Node: { IsDirectory: false } single }:
                return new[] { single };
            case Node { IsDirectory: false } single:
                return new[] { single };
            case IList list:
                return list.OfType<INodeItem>()
                    .Select(item => item.Node)
                    .Where(node => node is { IsDirectory: false })
                    .Select(node => node!)
                    .Distinct()
                    .ToList();
            default:
                return Array.Empty<Node>();
        }
    }

    public static bool CanDelete(object? parameter) => DeleteHandler is not null && !IsBusy() && FilesFrom(parameter).Count > 0;

    public static void RequestDelete(IReadOnlyList<Node> files, bool recycle)
    {
        if (files.Count > 0)
        {
            DeleteHandler?.Invoke(files, recycle);
        }
    }
}
