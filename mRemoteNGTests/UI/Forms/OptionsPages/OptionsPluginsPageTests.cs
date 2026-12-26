using System.Linq;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.UI.Forms.OptionsPages;
using mRemoteNGTests.TestHelpers;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Forms.OptionsPages
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class OptionsPluginsPageTests : OptionsFormSetupAndTeardown
    {
        [Test]
        public void PluginListStartsBelowSettingsPanel()
        {
            ListViewTester listViewTester = new("lstOptionPages", _optionsForm);
            listViewTester.Select("Plugins");

            PluginsPage page = _optionsForm.FindControl<Panel>("pnlMain").Controls.OfType<PluginsPage>().Single();
            Panel settingsPanel = page.Controls.OfType<Panel>().Single();
            ListView pluginList = page.Controls.OfType<ListView>().Single();

            Assert.That(pluginList.Top, Is.GreaterThanOrEqualTo(settingsPanel.Bottom));
        }
    }
}
