using Bloxstrap.UI.Elements.Dialogs;
using Xunit;

namespace Bloxstrap.Tests;

public sealed class OverlayHotkeyTests
{
    [Fact]
    public void HostedBall_ClaimsShortcutOnlyWhileFocusedAndRejectsQueuedMessages()
    {
        int registrations = 0, releases = 0, toggles = 0;
        var key = new ServerOverlayWindow.BallHotkey(() => { registrations++; return true; }, () => releases++);
        void ToggleHubBall() => toggles++;

        key.Sync(false, 0);
        Assert.Equal(0, registrations);
        key.Sync(true, 150);
        key.Sync(true, 300);
        Assert.Equal(1, registrations);
        Assert.True(key.TryToggle(true, ToggleHubBall));
        Assert.False(key.TryToggle(false, ToggleHubBall));
        Assert.Equal(1, releases);
        key.Sync(false, 450);
        key.Sync(false, 600);
        Assert.Equal(1, releases);
        Assert.False(key.TryToggle(true, ToggleHubBall));
        Assert.Equal(1, toggles);

        key.Sync(true, 750);
        Assert.Equal(2, registrations);
        Assert.True(key.TryToggle(true, ToggleHubBall));
        Assert.Equal(2, toggles);
    }

    [Fact]
    public void StandaloneBall_RestoresOnlyWhenNotHiddenByTheUser()
    {
        var key = new ServerOverlayWindow.BallHotkey(() => true, () => { });
        key.Sync(false, 0);
        Assert.False(key.StandaloneVisible);
        key.Sync(true, 150);
        Assert.True(key.StandaloneVisible);
        key.Sync(false, 300);
        Assert.False(key.StandaloneVisible);
        key.Sync(true, 450);
        Assert.True(key.StandaloneVisible);

        Assert.True(key.TryToggle(true, null));
        Assert.False(key.StandaloneVisible);
        key.Sync(true, 600);
        key.Sync(false, 750);
        key.Sync(true, 900);
        Assert.False(key.StandaloneVisible);
        Assert.True(key.TryToggle(true, null));
        Assert.True(key.StandaloneVisible);
    }

    [Fact]
    public void Conflict_DoesNotHideBallOrReleaseAnUnownedShortcut()
    {
        int attempts = 0, releases = 0;
        var key = new ServerOverlayWindow.BallHotkey(() => ++attempts > 1, () => releases++);
        key.Sync(true, 0);
        key.Sync(true, 150);
        Assert.True(key.StandaloneVisible);
        Assert.False(key.TryToggle(true, null));
        Assert.Equal(1, attempts);
        key.Sync(false, 300);
        Assert.Equal(0, releases);
        key.Sync(true, 6000);
        Assert.True(key.TryToggle(true, null));
    }
}
