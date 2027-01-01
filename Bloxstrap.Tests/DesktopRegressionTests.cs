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
    public void RejoinUsesLauncherAndKeepsTheServerIdentity()
    {
        var game = new Models.Entities.ActivityData { PlaceId = 17, JobId = "session-a", RPCLaunchData = "ignored" };
        var info = UI.Elements.Dialogs.ServerOverlayWindow.RejoinStart("Luckstrap.exe", game);
        Assert.NotNull(info);
        Assert.Equal("Luckstrap.exe", info.FileName);
        Assert.Equal("roblox://experiences/start?placeId=17&gameInstanceId=session-a", Assert.Single(info.ArgumentList));
        Assert.Equal(Enums.LaunchMode.Player, new LaunchSettings(info.ArgumentList.ToArray()).RobloxLaunchMode);
        game.JobId = "";
        Assert.Null(UI.Elements.Dialogs.ServerOverlayWindow.RejoinStart("Luckstrap.exe", game));
        game.ServerType = Enums.ServerType.Private;
        Assert.Null(UI.Elements.Dialogs.ServerOverlayWindow.RejoinStart("Luckstrap.exe", game));
        game.AccessCode = "test-session";
        Assert.Contains("accessCode=test-session", Assert.Single(UI.Elements.Dialogs.ServerOverlayWindow.RejoinStart("Luckstrap.exe", game)!.ArgumentList));
        game.PlaceId = 0;
        Assert.Null(UI.Elements.Dialogs.ServerOverlayWindow.RejoinStart("Luckstrap.exe", game));
    }

    [Fact]
    public void TrackingOffPreservesPreferencesForWhenTrackingReturns()
    {
        var previous = App.Settings.Prop;
        try
        {
            App.Settings.Prop = new Models.Persistable.Settings
            {
                EnableActivityTracking = true, ShowServerDetails = true, ShowServerOverlay = true,
                UseDiscordRichPresence = true, HideRPCButtons = false
            };
            var model = new UI.ViewModels.Settings.IntegrationsViewModel();
            model.ActivityTrackingEnabled = false;
            Assert.False(App.Settings.Prop.EnableActivityTracking);
            Assert.True(model.DiscordActivityEnabled);
            model.ActivityTrackingEnabled = true;
            Assert.True(model.ServerOverlayEnabled);
            Assert.True(model.ShowServerDetailsEnabled);
            Assert.True(model.DiscordActivityJoinEnabled);
        }
        finally { App.Settings.Prop = previous; }
    }

    [Fact]
    public void StudioUsesManagedInstallWhenMissingAndRespectsUpdatePreference()
    {
        const string exe = @"C:\Program Files\Roblox\RobloxStudioBeta.exe";
        var direct = StudioPage.BuildStartInfo("Luckstrap.exe", exe, true, false);
        Assert.Equal(exe, direct.FileName);
        Assert.Empty(direct.ArgumentList);
        foreach (var (installed, updates) in new[] { (false, false), (false, true), (true, true) })
        {
            var info = StudioPage.BuildStartInfo("Luckstrap.exe", exe, installed, updates);
            Assert.Equal("Luckstrap.exe", info.FileName);
            Assert.Equal(Enums.LaunchMode.Studio, new LaunchSettings(info.ArgumentList.ToArray()).RobloxLaunchMode);
        }
    }

    private sealed class TestFlags(string path) : FastFlagManager
    {
        public override string FileLocation => path;
        public Exception? Error { get; private set; }
        protected override void ReportSaveError(Exception ex) => Error = ex;
    }

    [Fact]
    public void ExternalOverlayWriteRefreshesCleanSettingsButNotAnEditedDocument()
    {
        using var temp = new TestFolder();
        var flags = new TestFlags(Path.Combine(temp.Sub("external"), "settings.json"));
        flags.Save();
        OverlayPreferences.Save(flags.FileLocation, null, 144);
        Assert.True(flags.ReloadExternalFlags());
        Assert.Equal(144, OverlayPreferences.ReadCap(flags.Prop));
        Assert.False(flags.Changed);
        flags.Prop["Example"] = "draft";
        OverlayPreferences.Save(flags.FileLocation, null, 60);
        Assert.False(flags.ReloadExternalFlags());
        Assert.Equal("draft", flags.Prop["Example"]);
        Assert.True(flags.HasFileOnDiskChanged());
    }

    [Fact]
    public void FailedWriteDoesNotDiscardEditsOrMarkThemSaved()
    {
        using var temp = new TestFolder();
        string path = Path.Combine(temp.Sub("config"), "ClientAppSettings.json");
        var flags = new TestFlags(path);
        flags.Prop["Example"] = "old";
        flags.Save();
        Assert.True(flags.LastSaveSucceeded);
        flags.Prop["Example"] = "new";
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            flags.Save();
            Assert.NotNull(flags.Error);
            Assert.False(flags.LastSaveSucceeded);
            Assert.True(flags.Changed);
            Assert.Equal("old", flags.OriginalProp["Example"]);
        }
        Assert.Contains("old", File.ReadAllText(path));
        flags.Save();
        Assert.True(flags.LastSaveSucceeded);
        Assert.False(flags.Changed);
        Assert.Contains("new", File.ReadAllText(path));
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
