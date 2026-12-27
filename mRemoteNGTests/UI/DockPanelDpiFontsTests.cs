using System.Drawing;
using mRemoteNG.Themes;
using mRemoteNG.UI;
using mRemoteNG.UI.Tabs;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNGTests.UI
{
    [TestFixture]
    public class DockPanelDpiFontsTests
    {
        private ThemeBase _theme;
        private float _menuFontSize;

        [SetUp]
        public void Setup()
        {
            _theme = new VS2015LightTheme();
            using Font menuFont = SystemFonts.MenuFont;
            _menuFontSize = menuFont.SizeInPoints;
        }

        [TearDown]
        public void Teardown()
        {
            _theme = null;
        }

        [TestCase(9f, 96, 144, 6f)]
        [TestCase(9f, 96, 120, 7.2f)]
        [TestCase(9f, 144, 96, 13.5f)]
        [TestCase(9f, 192, 96, 18f)]
        public void ScaleFontSize_KeepsThePixelSizeOfTheTargetDpi(float size, int targetDpi, int systemDpi, float expected)
        {
            Assert.That(DockPanelDpiFonts.ScaleFontSize(size, targetDpi, systemDpi), Is.EqualTo(expected).Within(0.001f));
        }

        [TestCase(96, 96)]
        [TestCase(144, 144)]
        [TestCase(0, 96)]
        [TestCase(96, 0)]
        [TestCase(-1, 96)]
        public void ScaleFontSize_LeavesTheSizeAloneWhenThereIsNothingToScale(int targetDpi, int systemDpi)
        {
            Assert.That(DockPanelDpiFonts.ScaleFontSize(9f, targetDpi, systemDpi), Is.EqualTo(9f));
        }

        [Test]
        public void ApplyTo_ShrinksCaptionAndTabFontsOnAMonitorWithASmallerScaleThanThePrimary()
        {
            bool changed = DockPanelDpiFonts.ApplyTo(_theme, 96, 144);

            Assert.That(changed, Is.True);
            Assert.That(_theme.Skin.DockPaneStripSkin.TextFont.SizeInPoints, Is.EqualTo(_menuFontSize * 96 / 144).Within(0.01f));
            Assert.That(_theme.Skin.AutoHideStripSkin.TextFont.SizeInPoints, Is.EqualTo(_menuFontSize * 96 / 144).Within(0.01f));
        }

        [Test]
        public void ApplyTo_EnlargesCaptionAndTabFontsOnAMonitorWithALargerScaleThanThePrimary()
        {
            DockPanelDpiFonts.ApplyTo(_theme, 144, 96);

            Assert.That(_theme.Skin.DockPaneStripSkin.TextFont.SizeInPoints, Is.EqualTo(_menuFontSize * 1.5f).Within(0.01f));
            Assert.That(_theme.Skin.AutoHideStripSkin.TextFont.SizeInPoints, Is.EqualTo(_menuFontSize * 1.5f).Within(0.01f));
        }

        [Test]
        public void ApplyTo_ChangesNothingOnAMonitorWithTheScaleOfThePrimary()
        {
            Font before = _theme.Skin.DockPaneStripSkin.TextFont;

            bool changed = DockPanelDpiFonts.ApplyTo(_theme, 144, 144);

            Assert.That(changed, Is.False);
            Assert.That(_theme.Skin.DockPaneStripSkin.TextFont, Is.SameAs(before));
        }

        [Test]
        public void ApplyTo_ReportsNoChangeWhenTheFontsAlreadyFit()
        {
            DockPanelDpiFonts.ApplyTo(_theme, 96, 144);
            Font first = _theme.Skin.DockPaneStripSkin.TextFont;

            bool changedAgain = DockPanelDpiFonts.ApplyTo(_theme, 96, 144);

            Assert.That(changedAgain, Is.False);
            Assert.That(_theme.Skin.DockPaneStripSkin.TextFont, Is.SameAs(first));
        }

        [Test]
        public void ApplyTo_DoesNotCompoundWhenMovedBetweenMonitorsRepeatedly()
        {
            DockPanelDpiFonts.ApplyTo(_theme, 96, 144);
            DockPanelDpiFonts.ApplyTo(_theme, 144, 144);
            DockPanelDpiFonts.ApplyTo(_theme, 96, 144);
            DockPanelDpiFonts.ApplyTo(_theme, 144, 144);

            Assert.That(_theme.Skin.DockPaneStripSkin.TextFont.SizeInPoints, Is.EqualTo(_menuFontSize).Within(0.01f));
            Assert.That(_theme.Skin.AutoHideStripSkin.TextFont.SizeInPoints, Is.EqualTo(_menuFontSize).Within(0.01f));
        }

        [Test]
        public void ApplyTo_IgnoresAMissingTheme()
        {
            Assert.That(DockPanelDpiFonts.ApplyTo(null, 96, 144), Is.False);
        }

        [Test]
        public void Relayout_IgnoresAMissingDockPanel()
        {
            Assert.DoesNotThrow(() => DockPanelDpiFonts.Relayout(null));
        }

        [Test]
        public void MremoteNGAutoHideStrip_MeasureHeightGrowsWithFont()
        {
            using Font smallFont = new(SystemFonts.MenuFont.FontFamily, 9f, FontStyle.Regular, GraphicsUnit.Point);
            using Font largeFont = new(SystemFonts.MenuFont.FontFamily, 27f, FontStyle.Regular, GraphicsUnit.Point);

            int smallHeight = MremoteNGAutoHideStrip.MeasureHeight(smallFont);
            int largeHeight = MremoteNGAutoHideStrip.MeasureHeight(largeFont);

            Assert.That(largeHeight, Is.GreaterThan(smallHeight));
        }

        [Test]
        public void MremoteNGAutoHideStrip_MeasureHeightHandlesMissingFont()
        {
            Assert.That(MremoteNGAutoHideStrip.MeasureHeight(null), Is.EqualTo(31));
        }

        [Test]
        public void ThemeInfo_UsesMremoteAutoHideStripFactory()
        {
            new ThemeInfo("test", _theme, "", VisualStudioToolStripExtender.VsVersion.Vs2015);

            Assert.That(_theme.Extender.AutoHideStripFactory,
                        Is.TypeOf<MremoteAutoHideStripFactory>());
        }

        [Test]
        public void MremoteNGAutoHideStrip_UsesThemePaletteBackground()
        {
            using DockPanel dockPanel = new() { Theme = _theme };
            using AutoHideStripBase strip = _theme.Extender.AutoHideStripFactory.CreateAutoHideStrip(dockPanel);

            Assert.That(strip.BackColor,
                        Is.EqualTo(_theme.ColorPalette.MainWindowActive.Background));
        }
    }
}
