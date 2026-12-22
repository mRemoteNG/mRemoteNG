using System.Threading;
using BrightIdeasSoftware;
using mRemoteNG.Connection;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Controls.ConnectionTree;

/// <summary>
/// A connection tree that is being disposed has lost its columns while Windows can still ask for a row, for
/// instance when an accessibility client such as a screen reader has used the tree. Making that row must not
/// fail: it showed "Unable to cast object of type 'ListViewSubItem' to type 'OLVListSubItem'" in a dialog.
/// </summary>
[Apartment(ApartmentState.STA)]
public class ConnectionTreeRowWithoutColumnsTests
{
    [Test]
    public void RowCanBeMadeAfterTheColumnsAreGone()
    {
        ConnectionTreeModel model = new();
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "con1", Color = "Red" });
        model.AddRootNode(root);
        using mRemoteNG.UI.Controls.ConnectionTree.ConnectionTree tree = new() { ConnectionTreeModel = model };
        tree.ExpandAll();
        Assert.That(tree.UseCellFormatEvents, Is.True, "the tree formats each cell, which is where this failed");

        tree.Columns.Clear();

        OLVListItem row = null;
        Assert.DoesNotThrow(() => row = tree.MakeListViewItem(0));
        Assert.That(row.RowObject, Is.SameAs(root));
    }
}