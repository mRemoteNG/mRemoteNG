using mRemoteNG.Connection;
using mRemoteNG.Properties;
using NUnit.Framework;

namespace mRemoteNGTests.Connection
{
    /// <summary>
    /// New connections get the default panel's name as their Panel, so only another name keeps a
    /// connection in its own panel; the rest open in the connection panel selected last.
    /// </summary>
    public class ConnectionInitiatorPanelTests
    {
        [TestCase("Prod")]
        [TestCase("R&D")]
        public void AnotherPanelNameIsTheConnectionsOwnPanel(string panel)
        {
            Assert.That(ConnectionInitiator.HasOwnPanel(new ConnectionInfo { Panel = panel }), Is.True);
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("General")]
        [TestCase("general")]
        public void NoPanelOrTheDefaultPanelIsNotOwnPanel(string panel)
        {
            Assert.That(ConnectionInitiator.HasOwnPanel(new ConnectionInfo { Panel = panel }), Is.False);
        }

        [TestCase("Allgemein")]
        [TestCase("allgemein")]
        [TestCase("Général")]
        public void TranslatedDefaultPanelNameIsNotOwnPanel(string translatedDefault)
        {
            // New connections are given the translated name of the General panel as their Panel
            ConnectionInfo connection = new() { Panel = translatedDefault };

            Assert.That(ConnectionInitiator.HasOwnPanel(connection, translatedDefault), Is.False);
        }

        [Test]
        public void TranslatedDefaultNameDoesNotHideAnotherPanel()
        {
            Assert.That(ConnectionInitiator.HasOwnPanel(new ConnectionInfo { Panel = "Prod" }, "Allgemein"), Is.True);
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void SessionConnectionsReopenInTheirPanelUnlessTheDialogIsAlwaysShown(bool alwaysShowDialog, bool reopensInSavedPanel)
        {
            bool original = OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg;
            try
            {
                OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg = alwaysShowDialog;

                Assert.That(ConnectionInitiator.ReopensInSavedPanel, Is.EqualTo(reopensInSavedPanel));
            }
            finally
            {
                OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg = original;
            }
        }
    }
}
