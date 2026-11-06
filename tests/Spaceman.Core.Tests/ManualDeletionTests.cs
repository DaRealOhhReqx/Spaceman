using Spaceman.Core.Analysis;
using Spaceman.Core.Duplicates;
using Spaceman.Core.Model;
using Spaceman.Core.Scanning;

namespace Spaceman.Core.Tests;

public sealed class ManualDeletionTests : TempFolderFixture
{
    private async Task<(ScanResult Scan, List<Node> Files)> ScanAndPick(params string[] names)
    {
        var scan = await ScanAsync();
        return (scan, names.Select(n => Analyzer.Files(scan.Root).Single(f => f.Name == n)).ToList());
    }

    [Fact]
    public async Task DeletesTheChosenFilesAndReportsThemAsGone()
    {
        Write("a.bin", Bytes(1000, 1));
        Write("b.bin", Bytes(2000, 2));
        Write("keep.bin", Bytes(3000, 3));
        var (_, files) = await ScanAndPick("a.bin", "b.bin");

        var report = ManualDeletion.Delete(files, toRecycleBin: false, new RecordingRemover(), _ => false);

        Assert.All(report.Entries, e => Assert.Equal(CleanupOutcome.Deleted, e.Outcome));
        Assert.Equal(2, report.GoneNodes.Count);
        Assert.Equal(3000, report.FreedBytes);
        Assert.False(File.Exists(Path.Combine(DataDir, "a.bin")));
        Assert.False(File.Exists(Path.Combine(DataDir, "b.bin")));
        Assert.True(File.Exists(Path.Combine(DataDir, "keep.bin")));
    }

    [Fact]
    public async Task RecycleBinModeIsPassedOn()
    {
        Write("a.bin", Bytes(100, 1));
        var (_, files) = await ScanAndPick("a.bin");
        var remover = new RecordingRemover();

        var report = ManualDeletion.Delete(files, toRecycleBin: true, remover, _ => false);

        Assert.Equal(CleanupOutcome.Recycled, Assert.Single(report.Entries).Outcome);
        Assert.True(Assert.Single(remover.Calls).Recycle);
    }

    [Fact]
    public async Task ReadOnlyFile_IsDeletedWhenTheUserAsksForExactlyThatFile()
    {
        var path = Write("locked.bin", Bytes(100, 1));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var (_, files) = await ScanAndPick("locked.bin");

        var report = ManualDeletion.Delete(files, toRecycleBin: false, new RecordingRemover(), _ => false);

        Assert.Equal(CleanupOutcome.Deleted, Assert.Single(report.Entries).Outcome);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task AFileThatIsAlreadyGone_IsSkippedButStillLeavesTheTree()
    {
        var path = Write("vanished.bin", Bytes(100, 1));
        var (_, files) = await ScanAndPick("vanished.bin");
        File.Delete(path);
        var remover = new RecordingRemover();

        var report = ManualDeletion.Delete(files, toRecycleBin: false, remover, _ => false);

        Assert.Equal(CleanupOutcome.SkippedMissing, Assert.Single(report.Entries).Outcome);
        Assert.Empty(remover.Calls);
        Assert.Single(report.GoneNodes);
        Assert.Equal(0, report.DeletedCount);
    }

    [Fact]
    public async Task NetworkFile_NeedsPermanentDeletion()
    {
        var path = Write("remote.bin", Bytes(100, 1));
        var (_, files) = await ScanAndPick("remote.bin");
        var remover = new RecordingRemover();

        var recycled = ManualDeletion.Delete(files, toRecycleBin: true, remover, _ => true);

        Assert.Equal(CleanupOutcome.Failed, Assert.Single(recycled.Entries).Outcome);
        Assert.Contains("recycle bin", recycled.Entries[0].Message);
        Assert.True(File.Exists(path));
        Assert.Empty(recycled.GoneNodes);

        var permanent = ManualDeletion.Delete(files, toRecycleBin: false, remover, _ => true);

        Assert.Equal(CleanupOutcome.Deleted, Assert.Single(permanent.Entries).Outcome);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task AFailingFile_IsReported_AndTheOthersAreStillDeleted()
    {
        Write("bad.bin", Bytes(100, 1));
        Write("good.bin", Bytes(200, 2));
        var (_, files) = await ScanAndPick("bad.bin", "good.bin");
        var remover = new RecordingRemover
        {
            Failure = path => path.EndsWith("bad.bin") ? new UnauthorizedAccessException("Access denied") : null,
        };

        var report = ManualDeletion.Delete(files, toRecycleBin: false, remover, _ => false);

        var failed = Assert.Single(report.Entries, e => e.Outcome == CleanupOutcome.Failed);
        Assert.Equal("Access denied", failed.Message);
        Assert.Equal(1, report.DeletedCount);
        Assert.True(File.Exists(Path.Combine(DataDir, "bad.bin")));
        Assert.False(File.Exists(Path.Combine(DataDir, "good.bin")));
        Assert.Equal("good.bin", Assert.Single(report.GoneNodes).Name);
    }

    [Fact]
    public async Task Folders_AreNeverDeleted()
    {
        Write("sub/x.bin", Bytes(100, 1));
        var scan = await ScanAsync();
        var folder = scan.Root.Children.Single(c => c.Name == "sub");
        var remover = new RecordingRemover();

        var report = ManualDeletion.Delete(new[] { folder }, toRecycleBin: false, remover, _ => false);

        Assert.Equal(CleanupOutcome.Failed, Assert.Single(report.Entries).Outcome);
        Assert.Empty(remover.Calls);
        Assert.True(Directory.Exists(Path.Combine(DataDir, "sub")));
    }
}
