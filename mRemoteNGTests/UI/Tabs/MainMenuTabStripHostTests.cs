using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using mRemoteNG.Themes;
using mRemoteNG.UI.Tabs;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;
using WeifenLuo.WinFormsUI.ThemeVS2015;

namespace mRemoteNGTests.UI.Tabs
{
    [TestFixture]
    public class MainMenuTabStripHostTests
    {
        private sealed class Harness : System.IDisposable
        {
            public Form Form { get; }
            public DockPanel DockPanel { get; }
            public ToolStripPanel TopPanel { get; }
            public ToolStripPanel LeftPanel { get; }
            public MenuStrip Menu { get; }
            public MainMenuTabStripHost Host { get; }

            public Harness()
            {
                Form = new Form
                {
                    Width = 800,
                    Height = 600,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-10000, -10000)
                };

                DockPanel = new DockPanel
                {
                    Dock = DockStyle.Fill,
                    DocumentStyle = DocumentStyle.DockingWindow,
                    Theme = new VS2015LightTheme()
                };
                DockPanel.Theme.Extender.DockPaneStripFactory = new MremoteDockPaneStripFactory();

                TopPanel = new ToolStripPanel { Dock = DockStyle.Top };
                LeftPanel = new ToolStripPanel { Dock = DockStyle.Left };
                Menu = new MenuStrip { Dock = DockStyle.None, Stretch = false, GripStyle = ToolStripGripStyle.Visible };
                Menu.Items.Add(new ToolStripMenuItem("&File") { Margin = new Padding(0, 3, 0, 3) });
                Menu.Items.Add(new ToolStripMenuItem("&View") { Margin = new Padding(0, 3, 0, 3) });
                TopPanel.Join(Menu, 0);

                Form.Controls.Add(DockPanel);
                Form.Controls.Add(LeftPanel);
                Form.Controls.Add(TopPanel);
                Form.Show();

                Host = new MainMenuTabStripHost(DockPanel, Menu, TopPanel, () => false);
            }

            public DockContent AddDocument(string text)
            {
                var doc = new DockContent { Text = text, CloseButton = true, CloseButtonVisible = true };
                doc.Show(DockPanel, DockState.Document);
                Settle();
                return doc;
            }

            public static void Settle()
            {
                // The host defers its work with BeginInvoke; run it.
                for (int i = 0; i < 5; i++)
                    Application.DoEvents();
            }

            public void Dispose() => Form.Dispose();
        }

        [Test]
        public void Enabled_MovesTheMenuIntoTheDocumentTabStrip() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            DockContent doc = h.AddDocument("General");
            var strip = FindStrip(doc.Pane);
            int stripHeight = strip.Height;

            h.Host.Enabled = true;
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(strip));
            Assert.That(h.Host.IsHosted, Is.True);
            Assert.That(h.Menu.GripStyle, Is.EqualTo(ToolStripGripStyle.Hidden), "The grip is only for the toolbar row");
            Assert.That(strip.Height, Is.EqualTo(stripHeight), "The tab row should keep its height");
            Assert.That(h.Menu.Bottom, Is.LessThanOrEqualTo(strip.Height));
        });

        [Test]
        public void Disabled_PutsTheMenuBackInItsToolbarRow() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            h.AddDocument("General");
            int menuHeight = h.Menu.Height;

            h.Host.Enabled = true;
            Harness.Settle();
            h.Host.Enabled = false;
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(h.TopPanel));
            Assert.That(h.Host.IsHosted, Is.False);
            Assert.That(h.Menu.GripStyle, Is.EqualTo(ToolStripGripStyle.Visible));
            Assert.That(h.Menu.Items[0].Margin, Is.EqualTo(new Padding(0, 3, 0, 3)), "Item margins should be restored");
            Assert.That(h.Menu.Height, Is.EqualTo(menuHeight));
        });

        [Test]
        public void TheMenuGoesToTheLeftmostTopDocumentPane() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            DockContent left = h.AddDocument("Left");
            var right = new DockContent { Text = "Right" };
            right.Show(left.Pane, DockAlignment.Right, 0.5);
            Harness.Settle();

            h.Host.Enabled = true;
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(FindStrip(left.Pane)));
        });

        [Test]
        public void ClosingTheHostingPane_KeepsTheMenuAndMovesItToTheNextPane() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            DockContent left = h.AddDocument("Left");
            var right = new DockContent { Text = "Right" };
            right.Show(left.Pane, DockAlignment.Right, 0.5);
            Harness.Settle();
            h.Host.Enabled = true;
            Harness.Settle();
            DockPane rightPane = right.Pane;

            left.Close(); // the last content of the hosting pane: the pane and its strip are disposed
            Harness.Settle();

            Assert.That(h.Menu.IsDisposed, Is.False, "The menu must not be disposed with the tab strip");
            Assert.That(h.Menu.Parent, Is.SameAs(FindStrip(rightPane)));
        });

        [Test]
        public void ClosingEveryDocument_PutsTheMenuBackInItsToolbarRow() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            DockContent doc = h.AddDocument("Only");
            h.Host.Enabled = true;
            Harness.Settle();

            doc.Close();
            Harness.Settle();

            Assert.That(h.Menu.IsDisposed, Is.False);
            Assert.That(h.Menu.Parent, Is.SameAs(h.TopPanel));
            Assert.That(h.Host.IsHosted, Is.False);
        });

        [Test]
        public void AHiddenMenuStaysInItsToolbarRow() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            h.AddDocument("General");
            h.Host.Enabled = true;
            Harness.Settle();

            h.Menu.Visible = false;
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(h.TopPanel));

            h.Menu.Visible = true;
            Harness.Settle();

            Assert.That(h.Host.IsHosted, Is.True, "Showing the menu again should put it back in the tab row");
        });

        [Test]
        public void WhenDisabled_AMenuDraggedToAnotherToolbarStaysThere() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            h.AddDocument("General");

            h.LeftPanel.Join(h.Menu, 0);
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(h.LeftPanel));
        });

        [Test]
        public void Disabled_PutsTheMenuBackInTheToolbarItCameFrom() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            h.AddDocument("General");
            h.LeftPanel.Join(h.Menu, 0);
            Harness.Settle();

            h.Host.Enabled = true;
            Harness.Settle();
            Assert.That(h.Host.IsHosted, Is.True);

            h.Host.Enabled = false;
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(h.LeftPanel));
        });

        [Test]
        public void APaneTooNarrowForTheMenu_LeavesItInTheToolbarRowUntilItWidens() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            DockContent left = h.AddDocument("Left");
            var right = new DockContent { Text = "Right" };
            right.Show(left.Pane, DockAlignment.Right, 0.9);
            Harness.Settle();
            DockPaneStripNG leftStrip = FindStrip(left.Pane);

            h.Host.Enabled = true;
            Harness.Settle();

            Assert.That(h.Host.IsHosted, Is.False, $"A {leftStrip.Width}px wide pane cannot fit the menu beside its tabs");
            Assert.That(h.Menu.Parent, Is.SameAs(h.TopPanel));

            right.Pane.SetNestedDockingProportion(0.2); // like dragging the splitter
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(leftStrip));

            right.Pane.SetNestedDockingProportion(0.9);
            Harness.Settle();

            Assert.That(h.Menu.Parent, Is.SameAs(h.TopPanel));
        });

        [Test]
        public void InARightToLeftLayout_ClicksReachTheMirroredTabs() => DockPaneStripNGTests.RunWithMessagePump(() =>
        {
            using var h = new Harness();
            DockContent first = h.AddDocument("First document with a long name");
            for (int i = 0; i < 6; i++)
                h.AddDocument($"Another document with a long name {i}");
            h.Host.Enabled = true;
            Harness.Settle();
            DockPaneStripNG strip = FindStrip(first.Pane);
            Assert.That(h.Menu.Parent, Is.SameAs(strip));

            strip.RightToLeft = RightToLeft.Yes;
            Harness.Settle();

            // The visually leftmost tab sits where the menu is in a left-to-right layout.
            int index = -1;
            Rectangle visual = Rectangle.Empty;
            for (int i = 0; i < first.Pane.Contents.Count; i++)
            {
                object tab = DockPaneStripNGTests.GetTabAtIndex(strip, i);
                var rect = (Rectangle?)tab.GetType().GetProperty("Rectangle")?.GetValue(tab);
                if (rect is not { Width: > 0 })
                    continue;
                Rectangle mirrored = DrawHelper.RtlTransform(strip, rect.Value);
                if (index < 0 || mirrored.Left < visual.Left)
                {
                    index = i;
                    visual = mirrored;
                }
            }
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "No tab is showing");

            Point point = new(visual.Left + 8, visual.Top + visual.Height / 2);
            Assert.That(point.X, Is.LessThan(h.Menu.Width), "The test needs a tab where the menu would be in a left-to-right layout");

            MethodInfo hitTest = typeof(DockPaneStripNG).GetMethod("HitTest", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Point) }, null);
            Assert.That(hitTest.Invoke(strip, new object[] { point }), Is.EqualTo(index));
        });

        private static DockPaneStripNG FindStrip(DockPane pane)
        {
            foreach (Control c in pane.Controls)
            {
                if (c is DockPaneStripNG strip)
                    return strip;
            }

            Assert.Fail("The pane has no DockPaneStripNG");
            return null;
        }
    }
}
