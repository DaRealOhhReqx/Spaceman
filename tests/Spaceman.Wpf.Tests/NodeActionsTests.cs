using Spaceman.Core.Model;
using Spaceman.Wpf.ViewModels;

namespace Spaceman.Wpf.Tests;

public sealed class NodeActionsTests
{
    private sealed class Row : INodeItem
    {
        public Row(Node node)
        {
            Node = node;
        }

        public Node? Node { get; }
    }

    private static Node Item(string name, bool directory = false) => new(name, directory, null);

    [Fact]
    public void FilesFrom_TakesOneRowOrAListOfRows_AndLeavesOutFolders()
    {
        var a = Item("a");
        var b = Item("b");
        var folder = Item("dir", directory: true);

        Assert.Same(a, Assert.Single(NodeActions.FilesFrom(new Row(a))));
        Assert.Empty(NodeActions.FilesFrom(new Row(folder)));
        Assert.Empty(NodeActions.FilesFrom(null));
        Assert.Empty(NodeActions.FilesFrom("not a row"));

        var selection = new List<object> { new Row(a), new Row(folder), new Row(b), new Row(a) };
        Assert.Equal(new[] { a, b }, NodeActions.FilesFrom(selection));
    }
}
