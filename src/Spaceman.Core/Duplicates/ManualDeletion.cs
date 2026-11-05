using Spaceman.Core.Model;
using Spaceman.Core.Network;

namespace Spaceman.Core.Duplicates;

/// <summary>Deletes files that the user picked by hand (as opposed to the automatic duplicate cleanup).</summary>
public static class ManualDeletion
{
    /// <summary>
    /// Deletes the given files one by one and reports what happened to each. Folders are not deleted.
    /// Before a permanent deletion the read-only flag is removed, because the user asked for exactly this file to go.
    /// </summary>
    public static CleanupReport Delete(
        IReadOnlyList<Node> files,
        bool toRecycleBin,
        IFileRemover remover,
        Func<string, bool>? isNetworkPath = null,
        CancellationToken cancellationToken = default)
    {
        isNetworkPath ??= path => NetworkPaths.IsUnc(path) || NetworkPaths.IsNetworkDrive(path);
        var entries = new List<CleanupEntry>();
        var cancelled = false;

        foreach (var file in files)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            var path = file.FullPath;

            CleanupEntry Entry(CleanupOutcome outcome, string? message = null) =>
                new(DateTime.UtcNow, outcome, path, file.Size, string.Empty, message, file);

            if (file.IsDirectory)
            {
                entries.Add(Entry(CleanupOutcome.Failed, "Folders cannot be deleted here."));
            }
            else if (!File.Exists(path))
            {
                entries.Add(Entry(CleanupOutcome.SkippedMissing, "The file no longer exists."));
            }
            else if (toRecycleBin && isNetworkPath(path))
            {
                entries.Add(Entry(CleanupOutcome.Failed, "There is no recycle bin on network drives. Delete permanently instead."));
            }
            else
            {
                try
                {
                    if (!toRecycleBin)
                    {
                        ClearReadOnly(path);
                    }

                    remover.Remove(path, toRecycleBin);
                    entries.Add(Entry(toRecycleBin ? CleanupOutcome.Recycled : CleanupOutcome.Deleted));
                }
                catch (Exception ex)
                {
                    entries.Add(Entry(CleanupOutcome.Failed, ex.Message));
                }
            }
        }

        return new CleanupReport { Entries = entries, Cancelled = cancelled };
    }

    private static void ClearReadOnly(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            }
        }
        catch (Exception)
        {
            // The deletion itself reports the real problem.
        }
    }
}
