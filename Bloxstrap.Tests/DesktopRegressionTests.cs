using System.IO;
using System.Windows.Media;
using Bloxstrap.UI.Elements.Settings.Pages;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests;

public class DesktopRegressionTests
{
    [Theory]
    [InlineData(1920, 1040, 0, 0, 1320, 820)]
    [InlineData(1366, 728, 0, 0, 1320, 696)]
    [InlineData(1024, 728, 0, 0, 992, 696)]
    [InlineData(1536, 824, 1140, 736, 1320, 792)]
    [InlineData(1920, 1040, 1200, 742, 1200, 742)]
    [InlineData(1280, 680, 1700, 900, 1248, 648)]
    public void ShellFitsWorkingAreaAndKeepsManualSize(double sw, double sh, double oldW, double oldH, double width, double height)
    {
        var size = UI.Elements.Settings.MainWindow.FitWindow(new System.Windows.Size(sw, sh),
            new System.Windows.Size(1320, 820), oldW, oldH);
        Assert.Equal(width, size.Width);
        Assert.Equal(height, size.Height);
    }

    [Fact]
    public void ManualOldDefaultIsNotMigratedTwice()
    {
        var size = UI.Elements.Settings.MainWindow.FitWindow(new System.Windows.Size(1920, 1040),
            new System.Windows.Size(1320, 820), 1140, 736, true);
        Assert.Equal(new System.Windows.Size(1140, 736), size);
    }

    [Fact]
    public async Task PendingImageDoesNotDelayCompletedAvatar()
    {
        var pending = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var image = new DrawingImage();
        image.Freeze();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var task = FriendsPage.DeliverAvatarsAsync(new long[] {1, 2},
            (id, token) => id == 1 ? pending.Task.WaitAsync(token) : Task.FromResult<ImageSource?>(image),
            (id, _) => first.TrySetResult(id), cancel.Token);
        try
        {
            Assert.Equal(2L, await first.Task.WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.False(task.IsCompleted);
        }
        finally { pending.TrySetResult(null); }
        await task;
    }

    [Fact]
    public async Task CancelledRefreshDoesNotPublishLateAvatarToANewList()
    {
        using var cancel = new CancellationTokenSource();
        var late = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var image = new DrawingImage();
        image.Freeze();
        var row = new FriendItem { UserId = 1 };
        var work = FriendsPage.DeliverAvatarsAsync(new long[] { 1 }, (_, _) => late.Task,
            (_, value) => row.Avatar = value, cancel.Token);
        cancel.Cancel();
        late.SetResult(image);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        Assert.Null(row.Avatar);
    }

    [Fact]
    public void FolderInstallPreservesUserSettingsAndCopiesRuntime()
    {
        using var temp = new TestFolder();
        string src = temp.Sub("source"), dst = temp.Sub("installed");
        File.WriteAllText(Path.Combine(dst, "Settings.json"), "user");
        File.WriteAllText(Path.Combine(src, "Settings.json"), "not a payload");
        File.WriteAllText(Path.Combine(src, "Luckstrap.exe"), "launcher");
        File.WriteAllText(Path.Combine(src, "Luckstrap.dll"), "assembly");
        File.WriteAllText(Path.Combine(src, "Luckstrap.runtimeconfig.json"), "config");
        File.WriteAllText(Path.Combine(src, "Luckstrap.deps.json"), "deps");
        File.WriteAllText(Path.Combine(src, "System.Security.Cryptography.ProtectedData.dll"), "required");
        Directory.CreateDirectory(Path.Combine(src, "zh-CN"));
        File.WriteAllText(Path.Combine(src, "zh-CN", "Luckstrap.resources.dll"), "translations");
        Filesystem.CopyPayloadFolder(src, dst);
        Assert.Equal("user", File.ReadAllText(Path.Combine(dst, "Settings.json")));
        Assert.Equal("translations", File.ReadAllText(Path.Combine(dst, "zh-CN", "Luckstrap.resources.dll")));
        Assert.Equal("required", File.ReadAllText(Path.Combine(dst, "System.Security.Cryptography.ProtectedData.dll")));
    }

    [Fact]
    public void IncompletePackageDoesNotReplaceAnExistingLauncher()
    {
        using var temp = new TestFolder();
        string src = temp.Sub("new"), dst = temp.Sub("old");
        File.WriteAllText(Path.Combine(src, "Luckstrap.exe"), "new");
        File.WriteAllText(Path.Combine(dst, "Luckstrap.exe"), "old");
        Assert.ThrowsAny<IOException>(() => Filesystem.CopyPayloadFolder(src, dst));
        Assert.Equal("old", File.ReadAllText(Path.Combine(dst, "Luckstrap.exe")));
    }

    private sealed class TestFolder : IDisposable
    {
        private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("ls-payload-");
        public string Sub(string name) => _dir.CreateSubdirectory(name).FullName;
        public void Dispose() => _dir.Delete(true);
    }
}
