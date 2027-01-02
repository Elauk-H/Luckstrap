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

    [Theory]
    [InlineData(42, 42, false, true)]
    [InlineData(42, 99, true, true)]
    [InlineData(42, 99, false, false)]
    [InlineData(0, 0, false, false)]
    public void BacktickShortcutOnlyClaimsTheActiveGameOrItsPanel(int game, int foreground, bool panel, bool expected)
        => Assert.Equal(expected, UI.Elements.Dialogs.GameOverlayWindow.AllowPanelKey(game, foreground, panel));

    [Theory]
    [InlineData(true, true, false, true, true)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, true, true, true, true)]
    [InlineData(false, false, true, true, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(false, true, true, false, false)]
    public void PinsSurviveTheHubButNotLeavingTheGame(bool hub, bool enabled, bool pin, bool foreground, bool expected)
        => Assert.Equal(expected, UI.Elements.Dialogs.GameOverlayWindow.ShouldShow(hub, enabled, pin, foreground));

    [Fact]
    public void DetachedPanelsStayOnTheirMonitorAfterDragging()
    {
        var bounds = new System.Windows.Rect(-1440, 50, 1440, 850);
        var point = UI.Elements.Dialogs.GameOverlayWindow.Fit(bounds, -200, -50, 480, 240);
        Assert.Equal(-480, point.X);
        Assert.Equal(50, point.Y);
    }

    [Theory]
    [InlineData(0, 0, 0, "00:00", 60000)]
    [InlineData(8, 3, 12, "08:03", 48000)]
    [InlineData(23, 59, 59, "23:59", 1000)]
    public void ToolbarClockShowsLocal24HourTimeAndWaitsForNextMinute(int h, int m, int s, string text, int wait)
    {
        var time = new DateTime(2027, 1, 2, h, m, s);
        var clock = UI.Elements.Dialogs.GameOverlayWindow.ClockReading(time);
        Assert.Equal(text, clock.Text);
        Assert.Equal(TimeSpan.FromMilliseconds(wait), clock.Delay);
    }

    [Theory]
    [InlineData(Enums.BackdropMode.Acrylic)]
    [InlineData(Enums.BackdropMode.LiquidGlass)]
    [InlineData(Enums.BackdropMode.Mica)]
    [InlineData(Enums.BackdropMode.Solid)]
    public void AccentNeverDyesAMonochromeBackground(Enums.BackdropMode mode)
    {
        foreach (var basis in new[] { Colors.White, Color.FromRgb(15, 15, 15) })
        {
            var glass = UI.WindowBackdropHelper.TintColor(mode, basis, Colors.Lime);
            Assert.Equal(glass.R, glass.G);
            Assert.Equal(glass.R, glass.B);
            Assert.Equal(glass, UI.WindowBackdropHelper.TintColor(mode, basis, Colors.Red));
            Assert.True(basis == Colors.White ? glass.R >= 235 : glass.R < 45);
        }
    }

    [Fact]
    public void SearchNearLowerRightKeepsMiniPlayerAnchorWhenCollapsed()
    {
        var area = new System.Windows.Rect(-1024, 0, 1024, 720);
        var anchor = new System.Windows.Point(-340, 532);
        var expanded = UI.Elements.Dialogs.GameOverlayWindow.PlayerBounds(area, anchor, true);
        Assert.Equal(new System.Windows.Rect(-640, 260, 640, 460), expanded);
        Assert.Equal(new System.Windows.Rect(-340, 532, 332, 176), UI.Elements.Dialogs.GameOverlayWindow.PlayerBounds(area, anchor, false));
        Assert.Equal(new System.Windows.Rect(0, 0, 320, 200), UI.Elements.Dialogs.GameOverlayWindow.PlayerBounds(new System.Windows.Rect(0, 0, 320, 200), new System.Windows.Point(10, 10), true));
    }

    [Fact]
    public void PartiallyVisibleGameOffersEnoughSpaceForTheLibraryWithoutMovingOtherTools()
    {
        var work = new System.Windows.Rect(-1200, 0, 1200, 760);
        var game = new System.Windows.Rect(-320, 560, 320, 200);
        Assert.Equal(work, UI.Elements.Dialogs.GameOverlayWindow.PlayerArea(game, work, true));
        Assert.Equal(game, UI.Elements.Dialogs.GameOverlayWindow.PlayerArea(game, work, false));
        var ample = new System.Windows.Rect(-900, 50, 700, 500);
        Assert.Equal(ample, UI.Elements.Dialogs.GameOverlayWindow.PlayerArea(ample, work, true));
    }

    [Fact]
    public void FloatingToolsUseTheGameClientBoundsAndNeverEscapeWhenTheGameMoves()
    {
        var work = new System.Windows.Rect(200, 100, 800, 600);
        var partial = new System.Windows.Rect(-100, 118, 850, 525);
        Assert.Equal(new System.Windows.Rect(200, 118, 550, 525), UI.Elements.Dialogs.GameOverlayWindow.VisibleGameArea(work, partial));
        Assert.Equal(work, UI.Elements.Dialogs.GameOverlayWindow.VisibleGameArea(work, System.Windows.Rect.Empty));
        Assert.Equal(work, UI.Elements.Dialogs.GameOverlayWindow.VisibleGameArea(work, new System.Windows.Rect(0,0,50,60)));
    }

    [Fact]
    public void MismatchedLauncherIsDetectedOnlyForDesktopPayloads()
    {
        using var temp = new TestFolder();
        var folder = temp.Sub("mixed");
        string exe = Path.Combine(folder, "Luckstrap.exe"), fxr = Path.Combine(folder, "hostfxr.dll");
        File.WriteAllText(exe, "desktop");
        File.WriteAllText(fxr, "runtime");
        Assert.False(Filesystem.HasMismatchedDesktopHost(folder));
        File.WriteAllLines(Path.Combine(folder, "Luckstrap.payload"), new[] {
            Integrations.UpdateService.ComputeSha256(exe) + "  Luckstrap.exe",
            Integrations.UpdateService.ComputeSha256(fxr) + "  hostfxr.dll" });
        Assert.False(Filesystem.HasMismatchedDesktopHost(folder));
        File.WriteAllText(exe, "lite");
        Assert.True(Filesystem.HasMismatchedDesktopHost(folder));
        Assert.Equal("lite", File.ReadAllText(exe));
    }

    [Fact]
    public void MixedLiteOverDesktopRetiresOnlyMatchingPayloadAndKeepsSettings()
    {
        using var temp = new TestFolder();
        var target = temp.Sub("desktop");
        var source = Path.Combine(temp.Sub("incoming"), "Luckstrap.exe");
        File.WriteAllText(source, "next");
        string At(string name) => Path.Combine(target, name);
        var owned = new[] { "Luckstrap.exe", "Luckstrap.dll", "Luckstrap.deps.json", "Luckstrap.runtimeconfig.json", "hostfxr.dll", "coreclr.dll", "custom.dll" };
        foreach (var name in owned) File.WriteAllText(At(name), "beta");
        var lines = owned.Select(n => $"{Integrations.UpdateService.ComputeSha256(At(n))}  {n}").ToArray();
        File.WriteAllLines(At("Luckstrap.payload"), lines);
        File.WriteAllText(At("Luckstrap.exe"), "lite");
        File.WriteAllText(At("custom.dll"), "user file");
        File.WriteAllText(At("Settings.json"), "keep");
        Filesystem.InstallSingleFile(source, At("Luckstrap.exe"));
        Assert.Equal("next", File.ReadAllText(At("Luckstrap.exe")));
        Assert.Equal("keep", File.ReadAllText(At("Settings.json")));
        Assert.Equal("user file", File.ReadAllText(At("custom.dll")));
        foreach (var name in new[] { "Luckstrap.payload", "Luckstrap.dll", "hostfxr.dll", "coreclr.dll" }) Assert.False(File.Exists(At(name)));
        var backup = Assert.Single(Directory.GetDirectories(target, "PreviousDesktop-*"));
        Assert.Equal("lite", File.ReadAllText(Path.Combine(backup, "Luckstrap.exe")));
        Assert.Equal("beta", File.ReadAllText(Path.Combine(backup, "Luckstrap.dll")));
    }

    [Fact]
    public void InvalidManifestDoesNotMoveOutsideFilesOrReplaceLauncher()
    {
        using var temp = new TestFolder();
        string target = temp.Sub("desktop"), source = Path.Combine(temp.Sub("incoming"), "Luckstrap.exe");
        string exe = Path.Combine(target, "Luckstrap.exe"), external = Path.Combine(target, "..", "unowned.dll");
        File.WriteAllText(source, "next"); File.WriteAllText(exe, "old"); File.WriteAllText(external, "outside");
        File.WriteAllText(Path.Combine(target, "Luckstrap.payload"), Integrations.UpdateService.ComputeSha256(external) + "  ../unowned.dll");
        Assert.ThrowsAny<IOException>(() => Filesystem.InstallSingleFile(source, exe));
        Assert.Equal("old", File.ReadAllText(exe));
        Assert.Equal("outside", File.ReadAllText(external));
    }

    [Fact]
    public void LinkedParentStopsVersionCleanupBeforeWalkingItsChildren()
    {
        var flags = new[] { FileAttributes.Directory, FileAttributes.Directory | FileAttributes.ReparsePoint, FileAttributes.Directory };
        Assert.True(Bootstrapper.HasLinkedAncestor(flags));
        Assert.False(Bootstrapper.HasLinkedAncestor(new[] { FileAttributes.Directory, FileAttributes.Directory }));
    }

    [Fact]
    public void CleanupNeverRemovesTheOtherInstalledProduct()
    {
        using var temp = new TestFolder();
        var v = temp.Sub("version-0123456789abcdef");
        File.WriteAllText(Path.Combine(v,"RobloxStudioBeta.exe"), "studio");
        Assert.False(Bootstrapper.CanRetireVersion(v, false, true));
        Assert.False(Bootstrapper.CanRetireVersion(v, true, false));
        Assert.True(Bootstrapper.CanRetireVersion(v, true, true));
        Assert.False(Bootstrapper.CanRetireVersion(temp.Sub("manual"), true, true));
    }

    [Fact]
    public void DesktopUpdateRejectsMismatchedZipAndIncompletePayload()
    {
        using var temp = new TestFolder();
        string src = temp.Sub("incomplete"), zip = Path.Combine(temp.Sub("downloads"), "desktop.zip");
        File.WriteAllText(Path.Combine(src, "Luckstrap.exe"), "incomplete");
        System.IO.Compression.ZipFile.CreateFromDirectory(src, zip);
        Assert.ThrowsAny<IOException>(() => Filesystem.StageDesktopUpdate(zip, new string('0', 64)));
        Assert.ThrowsAny<IOException>(() => Filesystem.StageDesktopUpdate(zip, Integrations.UpdateService.ComputeSha256(zip)));
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(zip)!));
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
