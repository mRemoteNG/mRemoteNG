using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Properties;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;
using mRemoteNG.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNGTests.UI.Window;

/// <summary>
/// While the tree filters as the user types, Up and Down in the search box move through the connections that
/// are left showing, and Enter opens the selected one or the only one.
/// </summary>
[Apartment(ApartmentState.STA)]
public class ConnectionTreeWindowSearchNavigationTests
{
    private bool _originalUseFilterSearch;
    private bool _originalAnimations;
    private ConnectionTreeWindow _window;
    private ConnectionInfo _sql01;
    private ConnectionInfo _sql02;
    private ConnectionInfo _web01;

    [SetUp]
    public void Setup()
    {
        _originalUseFilterSearch = Settings.Default.UseFilterSearch;
        _originalAnimations = OptionsAppearancePage.Default.EnableConnectionTreeAnimations;
        SetUseFilterSearch(true);
        OptionsAppearancePage.Default.EnableConnectionTreeAnimations = false;

        ConnectionTreeModel model = new();
        RootNodeInfo root = new(RootNodeType.Connection);
        ContainerInfo prod = new() { Name = "prod" };
        _sql01 = new ConnectionInfo { Name = "sql01" };
        _sql02 = new ConnectionInfo { Name = "sql02" };
        _web01 = new ConnectionInfo { Name = "web01" };
        root.AddChild(prod);
        prod.AddChildRange([_sql01, _web01, _sql02]);
        model.AddRootNode(root);

        _window = new ConnectionTreeWindow(new DockContent());
        _window.ConnectionTree.ConnectionTreeModel = model;
        _window.ConnectionTree.CollapseAll();
    }

    [TearDown]
    public void Teardown()
    {
        _window?.Dispose();
        SetUseFilterSearch(_originalUseFilterSearch);
        OptionsAppearancePage.Default.EnableConnectionTreeAnimations = _originalAnimations;
    }

    // Assigning a setting raises PropertyChanged even when the value is the same, and every connection tree
    // window that was ever created still listens to it, including the disposed ones of other tests. Filtering
    // is on by default, so only assign when the value has to change.
    private static void SetUseFilterSearch(bool value)
    {
        if (Settings.Default.UseFilterSearch != value)
            Settings.Default.UseFilterSearch = value;
    }

    private void Type(string text) => _window.txtSearch.Text = text;

    private void Press(Keys key)
    {
        // Control.OnKeyDown raises the KeyDown event the search box's handler is attached to
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(_window.txtSearch, new object[] { new KeyEventArgs(key) });
    }

    [Test]
    public void DownSelectsTheFirstMatch()
    {
        Type("sql");

        Press(Keys.Down);

        Assert.That(_window.SelectedNode, Is.SameAs(_sql01));
    }

    [Test]
    public void DownAndUpMoveThroughTheMatchesOnly()
    {
        Type("sql");

        Press(Keys.Down);
        Press(Keys.Down);
        Assert.That(_window.SelectedNode, Is.SameAs(_sql02), "web01 is filtered out, so it is skipped");

        Press(Keys.Up);
        Assert.That(_window.SelectedNode, Is.SameAs(_sql01));
    }

    [Test]
    public void StopsAtTheLastMatch()
    {
        Type("sql");

        Press(Keys.Down);
        Press(Keys.Down);
        Press(Keys.Down);

        Assert.That(_window.SelectedNode, Is.SameAs(_sql02));
    }

    [Test]
    public void UpWithNothingSelectedSelectsTheLastMatch()
    {
        Type("sql");

        Press(Keys.Up);

        Assert.That(_window.SelectedNode, Is.SameAs(_sql02));
    }

    [Test]
    public void UpAndDownDoNothingWhenNothingMatches()
    {
        Type("nothing-is-called-this");

        Assert.DoesNotThrow(() =>
        {
            Press(Keys.Down);
            Press(Keys.Up);
        });
        Assert.That(_window.SelectedNode, Is.Null);
    }

    [Test]
    public void UpAndDownStayOnTheOnlyMatch()
    {
        Type("sql01");
        Press(Keys.Down);
        Assert.That(_window.SelectedNode, Is.SameAs(_sql01));

        // They used to clear the selection when the box had no list of matches to walk
        Press(Keys.Down);
        Press(Keys.Up);

        Assert.That(_window.SelectedNode, Is.SameAs(_sql01));
    }

    [Test]
    public void EnterTargetIsTheOnlyMatchWhenNothingIsSelected()
    {
        Type("web");

        Assert.That(_window.FindEnterTarget(), Is.SameAs(_web01));
    }

    [Test]
    public void EnterTargetIsTheSelectedMatch()
    {
        Type("sql");
        Press(Keys.Down);
        Press(Keys.Down);

        Assert.That(_window.FindEnterTarget(), Is.SameAs(_sql02));
    }

    [Test]
    public void EnterHasNoTargetWhenSeveralMatchAndNoneIsSelected()
    {
        Type("sql");

        Assert.That(_window.FindEnterTarget(), Is.Null);
    }

    [Test]
    public void EnterHasNoTargetWhenAFolderIsSelected()
    {
        Type("sql");
        _window.ConnectionTree.SelectObject(_sql01.Parent);

        // Enter would otherwise open every connection in the folder
        Assert.That(_window.FindEnterTarget(), Is.Null);
    }
}