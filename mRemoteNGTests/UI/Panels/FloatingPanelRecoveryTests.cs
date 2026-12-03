using System.Drawing;
using mRemoteNG.UI.Panels;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Panels
{
    public class FloatingPanelRecoveryTests
    {
        private const int TitleBarHeight = 20;

        // Two side by side 1920x1040 working areas (taskbar takes the bottom 40px)
        private static readonly Rectangle LeftScreen = new Rectangle(0, 0, 1920, 1040);
        private static readonly Rectangle RightScreen = new Rectangle(1920, 0, 1920, 1040);
        private static readonly Rectangle[] BothScreens = {LeftScreen, RightScreen};
        private static readonly Rectangle[] LeftScreenOnly = {LeftScreen};

        [Test]
        public void WindowFullyOnScreenIsNotMoved()
        {
            var bounds = new Rectangle(100, 100, 800, 600);
            Assert.That(FloatingPanelRecovery.GetBoundsInView(bounds, BothScreens, TitleBarHeight), Is.EqualTo(bounds));
        }

        [Test]
        public void WindowPartiallyOffScreenWithReachableTitleBarIsNotMoved()
        {
            // User dragged it mostly off the right edge, but the title bar can still be grabbed
            var bounds = new Rectangle(1700, 500, 800, 600);
            Assert.That(FloatingPanelRecovery.GetBoundsInView(bounds, LeftScreenOnly, TitleBarHeight), Is.EqualTo(bounds));
        }

        [Test]
        public void WindowSpanningTwoScreensIsNotMoved()
        {
            var bounds = new Rectangle(1500, 100, 800, 600);
            Assert.That(FloatingPanelRecovery.GetBoundsInView(bounds, BothScreens, TitleBarHeight), Is.EqualTo(bounds));
        }

        [Test]
        public void WindowOnDisconnectedMonitorMovesToNearestScreen()
        {
            // Was on the right monitor, which has been unplugged
            var bounds = new Rectangle(2200, 300, 800, 600);
            var result = FloatingPanelRecovery.GetBoundsInView(bounds, LeftScreenOnly, TitleBarHeight);
            Assert.That(result, Is.EqualTo(new Rectangle(1120, 300, 800, 600)));
        }

        [Test]
        public void WindowWithTitleBarAboveScreenIsMovedDown()
        {
            var bounds = new Rectangle(100, -300, 800, 600);
            var result = FloatingPanelRecovery.GetBoundsInView(bounds, BothScreens, TitleBarHeight);
            Assert.That(result, Is.EqualTo(new Rectangle(100, 0, 800, 600)));
        }

        [Test]
        public void WindowLargerThanScreenIsShrunkToFit()
        {
            var bounds = new Rectangle(-5000, -5000, 2500, 1500);
            var result = FloatingPanelRecovery.GetBoundsInView(bounds, LeftScreenOnly, TitleBarHeight);
            Assert.That(result, Is.EqualTo(LeftScreen));
        }

        [Test]
        public void WindowMovesToClosestOfSeveralScreens()
        {
            // Far off to the right of both screens
            var bounds = new Rectangle(9000, 200, 400, 300);
            var result = FloatingPanelRecovery.GetBoundsInView(bounds, BothScreens, TitleBarHeight);
            Assert.That(RightScreen.Contains(result), Is.True);
            Assert.That(result.Size, Is.EqualTo(bounds.Size));
        }

        [Test]
        public void SlimSliverOfTitleBarOnScreenIsNotEnough()
        {
            // Only 10px of the title bar pokes onto the screen: too small to grab reliably
            var bounds = new Rectangle(1910, 100, 800, 600);
            var result = FloatingPanelRecovery.GetBoundsInView(bounds, LeftScreenOnly, TitleBarHeight);
            Assert.That(result, Is.EqualTo(new Rectangle(1120, 100, 800, 600)));
        }

        [Test]
        public void NoScreensLeavesBoundsUnchanged()
        {
            var bounds = new Rectangle(100, 100, 800, 600);
            Assert.That(FloatingPanelRecovery.GetBoundsInView(bounds, new Rectangle[0], TitleBarHeight), Is.EqualTo(bounds));
        }
    }
}
