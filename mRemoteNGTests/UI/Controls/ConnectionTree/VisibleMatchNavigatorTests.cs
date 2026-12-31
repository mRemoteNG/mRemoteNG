using System.Collections.Generic;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.UI.Controls.ConnectionTree;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Controls.ConnectionTree;

public class VisibleMatchNavigatorTests
{
    private ConnectionInfo _first;
    private ConnectionInfo _second;
    private ConnectionInfo _third;
    private List<ConnectionInfo> _visible;

    [SetUp]
    public void Setup()
    {
        _first = new ConnectionInfo { Name = "first" };
        _second = new ConnectionInfo { Name = "second" };
        _third = new ConnectionInfo { Name = "third" };
        _visible = [_first, _second, _third];
    }

    [Test]
    public void DownWithNothingSelectedGoesToTheFirst()
    {
        Assert.That(VisibleMatchNavigator.Step(_visible, null, forward: true), Is.SameAs(_first));
    }

    [Test]
    public void UpWithNothingSelectedGoesToTheLast()
    {
        Assert.That(VisibleMatchNavigator.Step(_visible, null, forward: false), Is.SameAs(_third));
    }

    [Test]
    public void DownGoesToTheNext()
    {
        Assert.That(VisibleMatchNavigator.Step(_visible, _first, forward: true), Is.SameAs(_second));
        Assert.That(VisibleMatchNavigator.Step(_visible, _second, forward: true), Is.SameAs(_third));
    }

    [Test]
    public void UpGoesToThePrevious()
    {
        Assert.That(VisibleMatchNavigator.Step(_visible, _third, forward: false), Is.SameAs(_second));
        Assert.That(VisibleMatchNavigator.Step(_visible, _second, forward: false), Is.SameAs(_first));
    }

    [Test]
    public void StopsAtEitherEnd()
    {
        Assert.That(VisibleMatchNavigator.Step(_visible, _third, forward: true), Is.SameAs(_third));
        Assert.That(VisibleMatchNavigator.Step(_visible, _first, forward: false), Is.SameAs(_first));
    }

    [Test]
    public void SelectionThatIsNotShowingStartsFromTheEnd()
    {
        ConnectionInfo hiddenByTheFilter = new() { Name = "hidden" };

        Assert.That(VisibleMatchNavigator.Step(_visible, hiddenByTheFilter, forward: true), Is.SameAs(_first));
        Assert.That(VisibleMatchNavigator.Step(_visible, hiddenByTheFilter, forward: false), Is.SameAs(_third));
    }

    [Test]
    public void NothingShowingGivesNothing()
    {
        Assert.That(VisibleMatchNavigator.Step([], _first, forward: true), Is.Null);
        Assert.That(VisibleMatchNavigator.Step([], null, forward: false), Is.Null);
    }

    [Test]
    public void EnterOpensTheSelectedConnectionThatIsShowing()
    {
        Assert.That(VisibleMatchNavigator.ForEnter(_visible, _second), Is.SameAs(_second));
    }

    [Test]
    public void EnterOpensTheOnlyConnectionShowingWhenNothingIsSelected()
    {
        Assert.That(VisibleMatchNavigator.ForEnter([_second], null), Is.SameAs(_second));
    }

    [Test]
    public void EnterOpensTheOnlyConnectionShowingWhenTheSelectionIsHiddenByTheFilter()
    {
        Assert.That(VisibleMatchNavigator.ForEnter([_second], _first), Is.SameAs(_second));
    }

    [Test]
    public void EnterDoesNothingWhenSeveralAreShowingAndNoneIsSelected()
    {
        Assert.That(VisibleMatchNavigator.ForEnter(_visible, null), Is.Null);
    }

    [Test]
    public void EnterDoesNothingWhenNothingIsShowing()
    {
        Assert.That(VisibleMatchNavigator.ForEnter([], null), Is.Null);
    }
}