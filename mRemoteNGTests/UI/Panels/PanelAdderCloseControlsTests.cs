using System.Linq;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.UI.Panels;
using mRemoteNG.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNGTests.UI.Panels;

/// <summary>
/// The General panel cannot be closed. Whether a panel is the General panel depends on its name, so its
/// close button and the Close item of its menu have to follow the name when the panel is renamed.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class PanelAdderCloseControlsTests
{
    private static ConnectionWindow CreatePanel(string name)
    {
        ConnectionWindow panel = new(new DockContent(), name);
        PanelAdder.BuildConnectionWindowContextMenu(panel);
        return panel;
    }

    private static ToolStripItem CloseMenuItem(ConnectionWindow panel) =>
        panel.TabPageContextMenuStrip.Items.Find(PanelAdder.CloseMenuItemName, false).Single();

    [Test]
    public void OrdinaryPanelCanBeClosed()
    {
        using ConnectionWindow panel = CreatePanel("Prod");

        Assert.That(panel.CloseButton, Is.True);
        Assert.That(panel.CloseButtonVisible, Is.True);
        Assert.That(CloseMenuItem(panel).Available, Is.True);
    }

    [Test]
    public void GeneralPanelCannotBeClosed()
    {
        using ConnectionWindow panel = CreatePanel("General");

        Assert.That(panel.CloseButton, Is.False);
        Assert.That(panel.CloseButtonVisible, Is.False);
        Assert.That(CloseMenuItem(panel).Available, Is.False);
    }

    [Test]
    public void PanelRenamedFromGeneralCanBeClosed()
    {
        using ConnectionWindow panel = CreatePanel("General");

        panel.SetFormText("Prod");
        PanelAdder.UpdateCloseControls(panel);

        Assert.That(panel.CloseButton, Is.True);
        Assert.That(panel.CloseButtonVisible, Is.True);
        Assert.That(CloseMenuItem(panel).Available, Is.True);
    }

    [Test]
    public void PanelRenamedToGeneralCannotBeClosed()
    {
        using ConnectionWindow panel = CreatePanel("Prod");

        panel.SetFormText("General");
        PanelAdder.UpdateCloseControls(panel);

        Assert.That(panel.CloseButton, Is.False);
        Assert.That(panel.CloseButtonVisible, Is.False);
        Assert.That(CloseMenuItem(panel).Available, Is.False);
    }

    [Test]
    public void PanelWithoutAMenuStillGetsItsButtonsUpdated()
    {
        using ConnectionWindow panel = new(new DockContent(), "Prod");

        panel.SetFormText("General");

        Assert.DoesNotThrow(() => PanelAdder.UpdateCloseControls(panel));
        Assert.That(panel.CloseButton, Is.False);
    }
}