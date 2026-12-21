using System.Threading;
using System.Windows.Forms;
using mRemoteNG.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;
using WeifenLuo.WinFormsUI.ThemeVS2015;

namespace mRemoteNGTests.UI.Window
{
    [Apartment(ApartmentState.STA)]
    public class ConnectionSearchWindowTests
    {
        private Form _host;
        private DockPanel _dockPanel;
        private ConnectionTreeWindow _treeWindow;
        private ConnectionSearchWindow _searchWindow;

        [SetUp]
        public void Setup()
        {
            _host = new Form
            {
                Width = 800,
                Height = 600,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(-10000, -10000)
            };
            _dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                DocumentStyle = DocumentStyle.DockingWindow,
                Theme = new VS2015LightTheme()
            };
            _host.Controls.Add(_dockPanel);
            _host.Show();

            _treeWindow = new ConnectionTreeWindow(new DockContent());
            _treeWindow.Show(_dockPanel, DockState.DockLeft);
            _searchWindow = new ConnectionSearchWindow(_treeWindow);
        }

        [TearDown]
        public void Teardown()
        {
            _searchWindow?.Dispose();
            _treeWindow?.Dispose();
            _host?.Dispose();
        }

        [Test]
        public void SearchBarStartsInTheConnectionTreeWindow()
        {
            Assert.That(_treeWindow.SearchBarIsHostedHere);
        }

        [Test]
        public void SearchBoxIsATabStopOnlyWhileItIsInTheSearchWindow()
        {
            // DockPanelSuite gives the focus to a window's tab stops only
            bool tabStopInTreeWindow = _treeWindow.txtSearch.TabStop;

            _searchWindow.ShowIn(_dockPanel);
            Assert.That(_treeWindow.txtSearch.TabStop, Is.True, "in the search window");

            _searchWindow.Hide();
            Assert.That(_treeWindow.txtSearch.TabStop, Is.EqualTo(tabStopInTreeWindow), "back in the Connections window");
        }


        [Test]
        public void AutoHiddenSearchWindowIsSlidOutToTakeTheFocus()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockLeftAutoHide;
            Assert.That(_dockPanel.ActiveAutoHideContent, Is.Not.SameAs(_searchWindow), "collapsed to begin with");

            _treeWindow.FocusSearchBox();

            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_searchWindow));
        }

        [Test]
        public void RevealShowsAHiddenWindow()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.Hide();
            Assert.That(_searchWindow.IsHidden, Is.True);

            DockContentReveal.Reveal(_searchWindow);

            Assert.That(_searchWindow.IsHidden, Is.False);
        }

        [Test]
        public void EscapeBringsAnAutoHiddenConnectionsWindowBack()
        {
            _searchWindow.ShowIn(_dockPanel);
            _treeWindow.DockState = DockState.DockLeftAutoHide;
            Assert.That(_dockPanel.ActiveAutoHideContent, Is.Not.SameAs(_treeWindow), "collapsed to begin with");

            _treeWindow.FocusConnectionTree();

            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_treeWindow));
        }

        [Test]
        public void EscapeSlidesTheSearchWindowBackInSoItDoesNotCoverTheTree()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockLeftAutoHide;
            _treeWindow.FocusSearchBox();
            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_searchWindow), "slid out over the tree");

            _treeWindow.FocusConnectionTree();

            Assert.That(_dockPanel.ActiveAutoHideContent, Is.Null);
        }

        [Test]
        public void EnterInTheSearchBoxSlidesTheSearchWindowBackIn()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockLeftAutoHide;
            _treeWindow.FocusSearchBox();
            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_searchWindow), "slid out over the tree");

            PressKeyInSearchBox(Keys.Enter);

            Assert.That(_dockPanel.ActiveAutoHideContent, Is.Null);
        }

        [Test]
        public void UpAndDownKeepTheSearchWindowSlidOut()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockLeftAutoHide;
            _treeWindow.FocusSearchBox();

            PressKeyInSearchBox(Keys.Down);
            PressKeyInSearchBox(Keys.Up);

            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_searchWindow), "the box is still being used");
        }

        [Test]
        public void CollapseLeavesADockedWindowAlone()
        {
            _searchWindow.ShowIn(_dockPanel);

            DockContentReveal.Collapse(_searchWindow);

            Assert.That(_searchWindow.IsShowing);
            Assert.That(_searchWindow.DockState, Is.EqualTo(DockState.DockLeft));
        }

        [Test]
        public void MenuSlidesOutACollapsedSearchWindowInsteadOfHidingIt()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockLeftAutoHide;
            Assert.That(_searchWindow.IsCollapsed, "only its tab is showing");

            _searchWindow.ToggleOrReveal(_dockPanel);

            Assert.That(_searchWindow.IsShowing);
            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_searchWindow));
        }

        [Test]
        public void MenuHidesASearchWindowThatIsShowing()
        {
            _searchWindow.ShowIn(_dockPanel);

            _searchWindow.ToggleOrReveal(_dockPanel);

            Assert.That(_searchWindow.IsShowing, Is.False);
        }

        [Test]
        public void MenuHidesASearchWindowThatIsSlidOut()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockLeftAutoHide;
            _searchWindow.ToggleOrReveal(_dockPanel);
            Assert.That(_dockPanel.ActiveAutoHideContent, Is.SameAs(_searchWindow), "slid out");

            _searchWindow.ToggleOrReveal(_dockPanel);

            Assert.That(_searchWindow.IsShowing, Is.False);
        }

        [Test]
        public void MenuShowsAHiddenSearchWindow()
        {
            _searchWindow.ToggleOrReveal(_dockPanel);

            Assert.That(_searchWindow.IsShowing);
        }

        private void PressKeyInSearchBox(Keys key)
        {
            // Control.OnKeyDown raises the KeyDown event the search box's handler is attached to
            typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(_treeWindow.txtSearch, new object[] { new KeyEventArgs(key) });
        }

        [Test]
        public void EscapeShowsAHiddenConnectionsWindow()
        {
            _searchWindow.ShowIn(_dockPanel);
            _treeWindow.Hide();
            Assert.That(_treeWindow.IsHidden, Is.True);

            _treeWindow.FocusConnectionTree();

            Assert.That(_treeWindow.IsHidden, Is.False);
        }

        [Test]
        public void ShowingTheSearchWindowMovesTheSearchBarIntoIt()
        {
            _searchWindow.ShowIn(_dockPanel);

            Assert.That(_searchWindow.IsShowing);
            Assert.That(_treeWindow.searchBoxLayoutPanel.Parent, Is.SameAs(_searchWindow));
        }

        [Test]
        public void FirstShowDocksTheSearchWindowNextToTheTree()
        {
            _searchWindow.ShowIn(_dockPanel);

            Assert.That(_searchWindow.DockState, Is.EqualTo(DockState.DockLeft));
        }

        [Test]
        public void HidingTheSearchWindowReturnsTheSearchBar()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.Hide();

            Assert.That(_searchWindow.IsShowing, Is.False);
            Assert.That(_treeWindow.SearchBarIsHostedHere);
        }

        [Test]
        public void ClosingTheSearchWindowReturnsTheSearchBar()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.Close();

            Assert.That(_treeWindow.SearchBarIsHostedHere);
        }

        [Test]
        public void ReturnedSearchBarIsDockedBetweenTheMenuAndTheTree()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.Hide();

            Control.ControlCollection controls = _treeWindow.Controls;
            Assert.That(controls.GetChildIndex(_treeWindow.searchBoxLayoutPanel),
                Is.EqualTo(controls.GetChildIndex(_treeWindow.ConnectionTree) + 1));
            Assert.That(controls.GetChildIndex(_treeWindow.msMain),
                Is.GreaterThan(controls.GetChildIndex(_treeWindow.searchBoxLayoutPanel)));
        }

        [Test]
        public void DisposingTheSearchWindowKeepsTheSearchBar()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.Dispose();

            Assert.That(_treeWindow.SearchBarIsHostedHere);
            Assert.That(_treeWindow.searchBoxLayoutPanel.IsDisposed, Is.False);
        }

        [Test]
        public void ShowingAgainAfterHidingRestoresThePreviousPlace()
        {
            _searchWindow.ShowIn(_dockPanel);
            _searchWindow.DockState = DockState.DockRight;
            _searchWindow.Hide();

            _searchWindow.ShowIn(_dockPanel);

            Assert.That(_searchWindow.DockState, Is.EqualTo(DockState.DockRight));
            Assert.That(_treeWindow.searchBoxLayoutPanel.Parent, Is.SameAs(_searchWindow));
        }
    }
}
