using System.Linq;
using System.Threading;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Controls.ConnectionTree;

[Apartment(ApartmentState.STA)]
public class ConnectionTreeVisibleConnectionsTests
{
    private mRemoteNG.UI.Controls.ConnectionTree.ConnectionTree _tree;
    private ConnectionInfo _sql01;
    private ConnectionInfo _sql02;
    private ConnectionInfo _web01;
    private ConnectionInfo _lonely;
    private RootNodeInfo _root;

    [SetUp]
    public void Setup()
    {
        mRemoteNG.Properties.OptionsAppearancePage.Default.EnableConnectionTreeAnimations = false;
        // root
        // |- prod
        // |    |- sql01
        // |    |- web01
        // |    |- sql02
        // |- lonely
        ConnectionTreeModel model = new();
        RootNodeInfo root = _root = new(RootNodeType.Connection);
        ContainerInfo prod = new() { Name = "prod" };
        _sql01 = new ConnectionInfo { Name = "sql01" };
        _web01 = new ConnectionInfo { Name = "web01" };
        _sql02 = new ConnectionInfo { Name = "sql02" };
        _lonely = new ConnectionInfo { Name = "lonely" };
        root.AddChild(prod);
        root.AddChild(_lonely);
        prod.AddChildRange([_sql01, _web01, _sql02]);
        model.AddRootNode(root);

        _tree = new mRemoteNG.UI.Controls.ConnectionTree.ConnectionTree();
        _tree.ConnectionTreeModel = model;
        _tree.CollapseAll();
    }

    [TearDown]
    public void Teardown() => _tree.Dispose();

    [Test]
    public void FilteredTreeListsTheMatchesInTheOrderTheyAreShown()
    {
        _tree.ApplyFilter("sql");

        Assert.That(_tree.GetVisibleConnections(), Is.EqualTo(new[] { _sql01, _sql02 }));
    }

    [Test]
    public void FoldersAreNotListed()
    {
        _tree.ApplyFilter("sql");

        Assert.That(_tree.GetVisibleConnections().Any(c => c is ContainerInfo), Is.False);
    }

    [Test]
    public void ConnectionsHiddenByTheFilterAreNotListed()
    {
        _tree.ApplyFilter("sql");

        Assert.That(_tree.GetVisibleConnections(), Does.Not.Contain(_web01));
        Assert.That(_tree.GetVisibleConnections(), Does.Not.Contain(_lonely));
    }

    [Test]
    public void FilterThatMatchesNothingListsNothing()
    {
        _tree.ApplyFilter("nothing-is-called-this");

        Assert.That(_tree.GetVisibleConnections(), Is.Empty);
    }

    [Test]
    public void UnfilteredTreeListsOnlyWhatItsExpandedFoldersShow()
    {
        // The root is open and prod is collapsed, so only the connection in the root shows
        _tree.Expand(_root);
        Assert.That(_tree.GetVisibleConnections(), Is.EqualTo(new[] { _lonely }));

        _tree.ExpandAll();

        Assert.That(_tree.GetVisibleConnections(), Is.EquivalentTo(new[] { _sql01, _web01, _sql02, _lonely }));
    }
}