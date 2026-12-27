using System.Threading;
using System.Windows.Forms;
using mRemoteNG.Connection.Protocol.RDP;
using NUnit.Framework;

namespace mRemoteNGTests.Connection.Protocol;

[Apartment(ApartmentState.STA)]
public class RdpDesktopScaleFactorTests
{
    [TestCase(96, 100u)]
    [TestCase(120, 125u)]
    [TestCase(144, 150u)]
    [TestCase(168, 175u)]
    [TestCase(192, 200u)]
    public void ScaleFactorIsTheDpiAsAPercentageOf96(int dpi, uint expected)
    {
        Assert.That(RdpProtocol.ScaleFactorForDpi(dpi), Is.EqualTo(expected));
    }

    [Test]
    public void WindowDpiIsZeroWhenNoWindowHasAHandle()
    {
        using Control noHandle = new();

        Assert.That(RdpProtocol.GetWindowDpi(null, noHandle), Is.EqualTo(0));
    }

    [Test]
    public void WindowDpiComesFromTheFirstWindowWithAHandle()
    {
        using Control noHandle = new();
        using Form window = new() { ShowInTaskbar = false };
        _ = window.Handle;

        Assert.That(RdpProtocol.GetWindowDpi(noHandle, window), Is.EqualTo(window.DeviceDpi));
    }

    [Test]
    public void DisposedWindowsAreSkipped()
    {
        Form disposed = new();
        _ = disposed.Handle;
        disposed.Dispose();

        Assert.That(RdpProtocol.GetWindowDpi(disposed), Is.EqualTo(0));
    }
}
