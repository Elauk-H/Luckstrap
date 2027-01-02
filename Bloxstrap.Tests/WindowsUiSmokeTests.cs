using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using Microsoft.Win32;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class HostedWindowsUiFactAttribute : FactAttribute
    {
        public HostedWindowsUiFactAttribute(bool publishedVariants = false)
        {
            if (publishedVariants && String.IsNullOrEmpty(Environment.GetEnvironmentVariable("LUCKSTRAP_PUBLISH_ROOT")))
                Skip = "Runs in the release job with all published binaries.";
            if (!OperatingSystem.IsWindows() ||
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted" ||
                !(Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME") == "pull_request" ||
                  (Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME") == "push" &&
                   Environment.GetEnvironmentVariable("GITHUB_REF") == "refs/heads/main")))
            {
                Skip = "Requires a fresh GitHub-hosted Windows PR or main push runner.";
            }
        }
    }

    public class WindowsUiSmokeTests
    {
        [HostedWindowsUiFact(true)]
        public void PublishedVariants_UpgradeAndReopenInstalledLauncher()
        {
            var publish = Environment.GetEnvironmentVariable("LUCKSTRAP_PUBLISH_ROOT")!;
            AssertCleanRunner();
            var temp = Directory.CreateTempSubdirectory("ls-publish-");
            try
            {
                var package = Path.Combine(publish, "Luckstrap-Desktop-win-x64.zip");
                string staged = Utility.Filesystem.StageDesktopUpdate(package, Integrations.UpdateService.ComputeSha256(package));
                string install = temp.CreateSubdirectory("installed").FullName;
                string exe = Path.Combine(install, "Luckstrap.exe");
                string client = Directory.CreateDirectory(Path.Combine(install, "Modifications", "ClientSettings")).FullName;
                File.WriteAllText(Path.Combine(install, "Settings.json"), """{"Locale":"en","CheckForUpdates":false,"ShowFriends":false,"ConfirmLaunches":true}""");
                File.WriteAllText(Path.Combine(install, "State.json"), "{}");
                File.WriteAllText(Path.Combine(install, "RobloxState.json"), "{}");
                File.WriteAllText(Path.Combine(client, "ClientAppSettings.json"), "{}");
                using (var key = Registry.CurrentUser.CreateSubKey(App.UninstallKey)) key.SetValue("InstallLocation", install);
                void Verify(string path, string args, bool wrapper = false)
                {
                    var info = new ProcessStartInfo(path, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! };
                    // A stale per-user host root must not break the next launch from an installed shortcut.
                    string badRoot = temp.CreateSubdirectory("incomplete-runtime").FullName;
                    string bogusFxr = Directory.CreateDirectory(Path.Combine(badRoot, "host", "fxr", "8.0.0")).FullName;
                    File.WriteAllText(Path.Combine(bogusFxr, "hostfxr.dll"), "incomplete");
                    info.Environment["DOTNET_ROOT_X64"] = badRoot;
                    using var start = Process.Start(info)!;
                    Process? payload = null;
                    try
                    {
                        if (wrapper)
                        {
                            Assert.True(start.WaitForExit(20000));
                            Assert.Equal(0, start.ExitCode);
                            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Luckstrap", "RuntimeBootstrap");
                            payload = Assert.Single(Process.GetProcesses().Where(p => {
                                try { return p.ProcessName.StartsWith("Luckstrap-") && Path.GetDirectoryName(p.MainModule!.FileName) == cache; }
                                catch (Exception) { return false; }
                            }));
                        }
                        var app = payload ?? start;
                        WaitFor(app, "Home from " + path, w => FindById(w, "LaunchRobloxButton"));
                        var label = WaitFor(app, "published version", w => FindById(w, "VersionTag"));
                        Assert.Equal(App.DisplayVersion, label.Current.Name);
                    }
                    finally
                    {
                        StopLauncher(payload ?? start);
                        payload?.Dispose();
                    }
                }
                Utility.Filesystem.CopyPayloadFolder(Path.GetDirectoryName(staged)!, install);
                var preserved = new[] {
                    Path.Combine(install, "Modifications", "ReShade.ini"),
                    Path.Combine(Directory.CreateDirectory(Path.Combine(install, "Roblox")).FullName, "keep.txt") };
                foreach (var marker in preserved) File.WriteAllText(marker, "unchanged");
                // Recreate the field report: a Lite executable over a desktop install with stale dependencies.
                File.Copy(Path.Combine(publish, "publish", "lite-app", "Luckstrap.exe"), exe, true);
                Assert.True(Utility.Filesystem.HasMismatchedDesktopHost(install));
                // Repair the existing shortcut target from the complete ZIP, not only from another Lite.
                Verify(staged, "-menu -upgrade");
                Assert.False(Utility.Filesystem.HasMismatchedDesktopHost(install));
                Assert.True(Utility.Filesystem.PayloadMatches(Path.GetDirectoryName(staged)!, install));
                Verify(exe, "-menu");
                File.Copy(Path.Combine(publish, "publish", "lite-app", "Luckstrap.exe"), exe, true);
                Verify(Path.Combine(publish, "Luckstrap-lite.exe"), "-menu -upgrade", true);
                Assert.False(File.Exists(Path.Combine(install, "Luckstrap.payload")));
                Assert.False(File.Exists(Path.Combine(install, "hostfxr.dll")));
                Verify(exe, "-menu");
                Verify(staged, "-menu -upgrade");
                Assert.True(Utility.Filesystem.PayloadMatches(Path.GetDirectoryName(staged)!, install));
                Verify(exe, "-menu");
                var liteFolder = temp.CreateSubdirectory("lite-unpacked").FullName;
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(publish, $"Luckstrap-v{App.Version}-win-x64-lite-compressed.zip"), liteFolder);
                Verify(Path.Combine(liteFolder, "Luckstrap.exe"), "-menu -upgrade");
                Assert.False(File.Exists(Path.Combine(install, "hostfxr.dll")));
                Assert.True(Utility.Filesystem.PayloadMatches(liteFolder, install));
                Verify(exe, "-menu");
                foreach (string single in new[] { "full", "full-compressed" })
                {
                    var original = Path.Combine(publish, "publish", single, "Luckstrap.exe");
                    Verify(original, "-menu -upgrade");
                    Assert.Equal(Integrations.UpdateService.ComputeSha256(original), Integrations.UpdateService.ComputeSha256(exe));
                    Verify(exe, "-menu");
                }
                using var settings = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(install, "Settings.json")));
                Assert.True(settings.RootElement.GetProperty("ConfirmLaunches").GetBoolean());
                foreach (var marker in preserved) Assert.Equal("unchanged", File.ReadAllText(marker));
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(App.UninstallKey, throwOnMissingSubKey: false);
                temp.Delete(true);
            }
        }

        [HostedWindowsUiFact]
        public void InstallerWelcome_CanAdvanceToLocation()
        {
            AssertCleanRunner();
            using var process = StartLauncher();
            try
            {
                WaitFor(process, "welcome page language picker", window => FindById(window, "LanguagePicker"));
                // The installer ignores navigation clicks during its initial debounce interval.
                Thread.Sleep(600);
                var next = WaitFor(process, "enabled Next button", window => FindById(window, "NextButton"));
                Assert.IsType<InvokePattern>(next.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                WaitFor(process, "installation location page", window =>
                {
                    var button = FindById(window, "NextButton");
                    return button?.Current.Name == Resources.Strings.Common_Navigation_Install ? button : null;
                });
            }
            finally
            {
                StopLauncher(process);
            }
        }

        [HostedWindowsUiFact]
        public void SettingsMenu_OpensHomeAndDisplaysPerformanceParameters()
        {
            AssertCleanRunner();
            string directory = Directory.CreateTempSubdirectory("luckstrap-ui-").FullName;
            try
            {
                if (PackageDir is { } source)
                {
                    Utility.Filesystem.CopyPayloadFolder(source, directory);
                    foreach (string file in new[] { "coreclr.dll", "hostfxr.dll", "Luckstrap.dll", "System.Security.Cryptography.ProtectedData.dll", @"zh-CN\Luckstrap.resources.dll" })
                        Assert.True(File.Exists(Path.Combine(directory, file)), file);
                }
                else File.Copy(LauncherPath, Path.Combine(directory, "Luckstrap.exe"));
                File.WriteAllText(Path.Combine(directory, "Settings.json"),
                    PackageDir is null ? """{"Locale":"en","CheckForUpdates":false,"ShowFriends":false}""" :
                        System.Text.Json.JsonSerializer.Serialize(new
                        {
                            Locale = "zh-CN", CheckForUpdates = false, ShowFriends = false, AutoDayNight = false,
                            Theme = Enums.Theme.Dark, ThemeStyle = "Dark", AccentColor = "#2DD4BF",
                            BackdropMode = Enums.BackdropMode.LiquidGlass
                        }));
                File.WriteAllText(Path.Combine(directory, "State.json"), "{}");
                File.WriteAllText(Path.Combine(directory, "RobloxState.json"), "{}");

                // An installed launcher has a FastFlag file. Without it, startup opens a modal warning.
                string clientSettings = Path.Combine(directory, "Modifications", "ClientSettings");
                Directory.CreateDirectory(clientSettings);
                File.WriteAllText(Path.Combine(clientSettings, "ClientAppSettings.json"), "{}");

                using (var key = Registry.CurrentUser.CreateSubKey(App.UninstallKey))
                    key.SetValue("InstallLocation", directory);

                static void Invoke(AutomationElement button) => Assert.IsType<InvokePattern>(button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                using var process = StartLauncher(PackageDir is null ? null : Path.Combine(directory, "Luckstrap.exe"));
                try
                {
                    WaitFor(process, "home launch button", window => FindById(window, "LaunchRobloxButton"));
                    if (PackageDir is not null)
                    {
                        try { VerifyDesktopRoutes(process); }
                        catch (TimeoutException)
                        {
                            CaptureWindow(process, "timeout");
                            throw;
                        }
                    }
                    AutomationElement? PreviewControl(string id) => FindVisibleControl(process, id);
                    foreach (var id in new[] { "QuickLibrary", "QuickServers", "QuickCustomProfiles" })
                        WaitFor(process, id, w => FindById(w, id));
                    var preview = WaitFor(process, "preview button", w => FindById(w, "PreviewOverlayButton"));
                    if (PackageDir is not null) Assert.Equal("预览悬浮球", preview.Current.Name);
                    Invoke(preview);
                    var collapse = WaitFor(process, "preview panel", _ => PreviewControl("CollapseButton"));
                    var rejoin = PreviewControl("RejoinButton");
                    Assert.NotNull(rejoin);
                    Assert.False(rejoin.Current.IsEnabled);
                    string settingsFile = Path.Combine(clientSettings, "ClientAppSettings.json");
                    var beforePreview = File.ReadAllBytes(settingsFile);
                    foreach (var id in new[] { "FpsText", "RegionText", "LatencyText", "OverlayProfile", "MuteButton" })
                        WaitFor(process, id, _ => PreviewControl(id));
                    var cap = WaitFor(process, "144 FPS", _ => PreviewControl("Cap144"));
                    Assert.IsType<SelectionItemPattern>(cap.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                    WaitFor(process, "144 FPS preview", _ => PreviewControl("CapValue") is { Current.Name: "144 FPS" } label ? label : null);
                    var apply = PreviewControl("OverlayApply");
                    Assert.NotNull(apply);
                    Assert.False(apply.Current.IsEnabled);
                    Invoke(WaitFor(process, "preview mute", _ => PreviewControl("MuteButton")));
                    if (PackageDir is not null) CaptureWindow(process, "10-overlay", "CollapseButton");
                    Assert.Equal(beforePreview, File.ReadAllBytes(settingsFile));
                    Assert.Null(PreviewControl("CloudQuery"));
                    Assert.Null(PreviewControl("MusicAdd"));
                    Assert.Null(PreviewControl("ToolsTab"));
                    Invoke(collapse);
                    var ball = WaitFor(process, "latency ball", _ => PreviewControl("LatencyBall"));
                    if (PackageDir is not null) CaptureWindow(process, "12-ball", "LatencyBall");
                    Invoke(ball);
                    WaitFor(process, "frame cap retained", _ => PreviewControl("CapValue") is { Current.Name: "144 FPS" } label ? label : null);
                    Invoke(WaitFor(process, "preview close", _ => PreviewControl("DismissOverlay")));
                    var standalone = WaitFor(process, "game overlay without ball", w => PreviewControl("DismissOverlay") is null && PreviewControl("LatencyBall") is null ? FindById(w, "PreviewGameOverlay") : null);
                    Invoke(standalone);
                    void SwitchWidget(string id)
                    {
                        var button = WaitFor(process, id, _ => PreviewControl(id));
                        Assert.IsType<TogglePattern>(button.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
                    }
                    void Press(string id) => Invoke(WaitFor(process, id, _ => PreviewControl(id)));
                    void ShowBar() => Invoke(WaitFor(process, "show toolbar", w => FindById(w, "PreviewGameOverlay")));
                    VerifyToolbar(process);
                    foreach (var id in new[] { "KeepMusic", "MusicExpand", "CloudQuery", "BrowserAddress", "OverlayClock", "TimerStart", "LatencyBall", "OverlayVolume" })
                        Assert.Null(PreviewControl(id));
                    if (PackageDir is not null) CaptureWindow(process, "11-toolbar-time-dark", "CloseGameOverlay");
                    SwitchWidget("VolumeWidget");
                    VerifyPreviewVolume(process, "11-game-volume-dark");
                    SwitchWidget("KeepVolume");
                    Press("HideHub");
                    WaitFor(process, "锁定音量窗独立常驻", _ => PreviewControl("CloseGameOverlay") is null ? PreviewControl("OverlayVolume") : null);
                    ShowBar();
                    WaitFor(process, "恢复工具条", _ => PreviewControl("VolumeWidget"));
                    Press("RemoveVolume");
                    WaitFor(process, "单独关闭音量窗", _ => PreviewControl("OverlayVolume") is null ? PreviewControl("MusicWidget") : null);
                    Assert.Equal(beforePreview, File.ReadAllBytes(settingsFile));
                    SwitchWidget("ClockWidget");
                    SwitchWidget("TimerWidget");
                    SwitchWidget("MusicWidget");
                    WaitFor(process, "clock", _ => PreviewControl("OverlayClock") is { } t && t.Current.Name.Contains(':') ? t : null);
                    VerifyMusicPlayer(process, mini: true);
                    var musicVolume = Assert.IsType<RangeValuePattern>(WaitFor(process, "mini volume", _ => PreviewControl("MusicVolume")).GetCurrentPattern(RangeValuePattern.Pattern));
                    musicVolume.SetValue(31);
                    Press("MusicMute");
                    WaitFor(process, "music muted in mini mode", _ => musicVolume.Current.Value == 0 ? PreviewControl("MusicMute") : null);
                    if (PackageDir is not null) CaptureWindow(process, "11-music-mini-dark", "MusicExpand");
                    Press("MusicExpand");
                    VerifyMusicPlayer(process, mini: false);
                    ValuePattern CloudQuery()
                    {
                        var box = WaitFor(process, "CloudQuery", _ => PreviewControl("CloudQuery"));
                        return Assert.IsType<ValuePattern>(box.GetCurrentPattern(ValuePattern.Pattern));
                    }
                    void AssertLocalControlsHidden()
                    {
                        foreach (var id in new[] { "MusicAdd", "MusicLibraryList", "MusicQueueList" })
                            Assert.Null(PreviewControl(id));
                        Assert.True(PreviewControl("MusicToggle") is { Current.IsEnabled: false }, "云端搜索时保留空队列播放条");
                    }
                    var query = CloudQuery();
                    Assert.Empty(query.Current.Value);
                    Press("MusicMute");
                    WaitFor(process, "restore volume after expansion", _ => musicVolume.Current.Value == 31 ? PreviewControl("MusicVolume") : null);
                    Assert.NotNull(PreviewControl("MusicBrowseLocal"));
                    Press("MusicBrowseLocal");
                    WaitFor(process, "open library from empty search", _ => PreviewControl("MusicAdd"));
                    Assert.True(PreviewControl("MusicPlayLibrary") is { Current.IsEnabled: false });
                    Press("CloudSource");
                    query = CloudQuery();
                    Assert.True(PreviewControl("CloudSearch") is { Current.IsEnabled: false }, "空搜索框应显示禁用的搜索按钮");
                    AssertLocalControlsHidden();
                    Invoke(WaitFor(process, "start stopwatch", _ => PreviewControl("TimerStart")));
                    WaitFor(process, "stopwatch advanced", _ => PreviewControl("TimerValue") is { } t && t.Current.Name != "00:00:00" ? t : null);
                    if (PackageDir is not null)
                    {
                        CaptureWindow(process, "11-music-expanded-dark", "MusicCollapse");
                        CaptureWindow(process, "11-stopwatch", "KeepTimer");
                        CaptureWindow(process, "11-active-tools", "CloseGameOverlay");
                    }
                    Invoke(WaitFor(process, "reset stopwatch", _ => PreviewControl("TimerReset")));
                    WaitFor(process, "stopwatch reset", _ => PreviewControl("TimerValue") is { Current.Name: "00:00:00" } t ? t : null);
                    Assert.Null(PreviewControl("LatencyBall"));
                    Assert.Null(PreviewControl("Cap144"));

                    // 只编辑查询和检查可用状态，不提交联网搜索。
                    const string keyword = "星空";
                    query.SetValue(keyword);
                    WaitFor(process, "输入后启用搜索", _ => PreviewControl("CloudSearch"));
                    var mode = WaitFor(process, "播放模式", _ => PreviewControl("MusicMode"));
                    string originalMode = mode.Current.Name;
                    var modes = new HashSet<string>();
                    for (int i = 0; i < 3; i++)
                    {
                        string previous = mode.Current.Name;
                        Assert.True(modes.Add(previous), $"重复的播放模式：{previous}");
                        Invoke(mode);
                        WaitFor(process, "切换播放模式", _ => mode.Current.Name != previous ? mode : null);
                    }
                    Assert.Equal(originalMode, mode.Current.Name);
                    Press("LocalSource");
                    WaitFor(process, "MusicAdd", _ => PreviewControl("MusicAdd"));
                    Assert.NotNull(PreviewControl("MusicLibraryList"));
                    Assert.Null(PreviewControl("MusicQueueList"));
                    Assert.True(PreviewControl("MusicToggle") is { Current.IsEnabled: false }, "本地队列为空时应禁用播放按钮");
                    Assert.Null(PreviewControl("CloudQuery"));
                    Assert.Null(PreviewControl("CloudSearch"));
                    if (PackageDir is not null) CaptureWindow(process, "13-local-music", "KeepMusic");
                    Press("QueueSource");
                    WaitFor(process, "播放队列", _ => PreviewControl("MusicQueueList") is not null ? PreviewControl("QueueSource") : null);
                    Assert.Null(PreviewControl("MusicLibraryList"));
                    Assert.NotNull(PreviewControl("MusicRemove"));
                    Assert.NotNull(PreviewControl("MusicClear"));
                    Assert.True(PreviewControl("MusicToggle") is { Current.IsEnabled: false }, "队列页保留播放条");
                    if (PackageDir is not null) CaptureWindow(process, "13-music-queue-dark", "KeepMusic");
                    SwitchWidget("KeepMusic");
                    Press("MusicCollapse");
                    VerifyMusicPlayer(process, mini: true, locked: true);
                    Press("HideHub");
                    WaitFor(process, "收起主控时保留锁定的迷你播放器", _ => PreviewControl("CloseGameOverlay") is null ? PreviewControl("MusicExpand") : null);
                    if (PackageDir is not null) CaptureWindow(process, "11-music-mini-pinned-dark", "MusicExpand");
                    ShowBar();
                    WaitFor(process, "恢复主控和秒表", _ => PreviewControl("TimerStart"));
                    Press("MusicExpand");
                    VerifyMusicPlayer(process, mini: false, locked: true);
                    Assert.NotNull(PreviewControl("MusicQueueList"));
                    Assert.Null(PreviewControl("MusicLibraryList"));
                    Assert.Null(PreviewControl("CloudQuery"));
                    Invoke(WaitFor(process, "CloudSource", _ => PreviewControl("CloudSource")));
                    Assert.Equal(keyword, CloudQuery().Current.Value);
                    WaitFor(process, "切回云端后仍可搜索", _ => PreviewControl("CloudSearch"));
                    AssertLocalControlsHidden();

                    var hideClock = WaitFor(process, "toggle clock", _ => PreviewControl("ClockWidget"));
                    var toggle = Assert.IsType<TogglePattern>(hideClock.GetCurrentPattern(TogglePattern.Pattern));
                    toggle.Toggle();
                    WaitFor(process, "clock hidden independently", _ => PreviewControl("OverlayClock") is null ? PreviewControl("CloudQuery") : null);
                    toggle.Toggle();
                    WaitFor(process, "clock restored", _ => PreviewControl("OverlayClock"));
                    SwitchWidget("BallWidget");
                    Press("LatencyBall");
                    SwitchWidget("KeepBall");
                    if (PackageDir is not null) CaptureWindow(process, "12-locked-performance", "KeepBall");
                    Press("CollapseButton");
                    SwitchWidget("KeepClock");
                    SwitchWidget("KeepTimer");
                    if (PackageDir is not null) CaptureWindow(process, "11-locked-music", "KeepMusic");
                    Invoke(WaitFor(process, "hide while music and timer pinned", _ => PreviewControl("HideHub")));
                    WaitFor(process, "music and timer survive without main window", _ => PreviewControl("CloseGameOverlay") is null && PreviewControl("TimerStart") is not null ? PreviewControl("CloudQuery") : null);
                    Assert.Equal(keyword, CloudQuery().Current.Value);
                    Invoke(WaitFor(process, "show controls alongside music", w => FindById(w, "PreviewGameOverlay")));
                    SwitchWidget("KeepMusic");
                    SwitchWidget("KeepTimer");
                    SwitchWidget("BrowserWidget");
                    WaitFor(process, "browser toolbar", _ => PreviewControl("BrowserAddress"));
                    if (PackageDir is not null) CaptureWindow(process, "15-browser", "BrowserAddress");
                    Invoke(WaitFor(process, "collapse hub", _ => PreviewControl("HideHub")));
                    WaitFor(process, "only pinned widgets remain", _ => PreviewControl("CloudQuery") is null && PreviewControl("BrowserAddress") is null && PreviewControl("TimerValue") is null && PreviewControl("LatencyBall") is not null ? PreviewControl("OverlayClock") : null);
                    var clockRect = WaitFor(process, "clock window", _ => PreviewControl("OverlayClock")).Current.BoundingRectangle;
                    var ballRect = WaitFor(process, "ball on right", _ => PreviewControl("LatencyBall")).Current.BoundingRectangle;
                    Assert.True(ballRect.Top >= clockRect.Bottom + 12, $"Ball {ballRect} must clear the clock {clockRect}");
                    if (PackageDir is not null) CaptureWindow(process, "16-pinned-clock", "OverlayClock");
                    Invoke(WaitFor(process, "reopen hub", w => FindById(w, "PreviewGameOverlay")));
                    WaitFor(process, "browser returns with hub", _ => PreviewControl("BrowserAddress"));
                    SwitchWidget("KeepBrowser");
                    Invoke(WaitFor(process, "collapse with pinned browser", _ => PreviewControl("HideHub")));
                    WaitFor(process, "browser survives a hidden hub", _ => PreviewControl("CloseGameOverlay") is null && PreviewControl("CloudQuery") is null ? PreviewControl("BrowserAddress") : null);
                    SwitchWidget("KeepBrowser");
                    WaitFor(process, "browser unpinned in its own window", w => PreviewControl("BrowserAddress") is null ? FindById(w, "PreviewGameOverlay") : null);
                    Invoke(WaitFor(process, "reopen after unpin", w => FindById(w, "PreviewGameOverlay")));
                    Press("RemoveBrowser");
                    Press("LatencyBall");
                    Press("RemoveBall");
                    Press("RemoveTimer");
                    SwitchWidget("KeepClock");
                    var clockWindow = HostOf(WaitFor(process, "clock to move", _ => PreviewControl("OverlayClock")));
                    var clockOrigin = clockWindow.Current.BoundingRectangle;
                    var move = Assert.IsType<TransformPattern>(clockWindow.GetCurrentPattern(TransformPattern.Pattern));
                    Assert.True(move.Current.CanMove);
                    move.Move(clockOrigin.Left - 85, clockOrigin.Top + 50);
                    WaitFor(process, "clock moved", _ => Math.Abs(clockWindow.Current.BoundingRectangle.X - clockOrigin.X) >= 50 ? PreviewControl("OverlayClock") : null);
                    var clockBefore = clockWindow.Current.BoundingRectangle;
                    Press("RemoveClock");
                    WaitFor(process, "explicit close dismissed only the clock", _ => PreviewControl("OverlayClock") is null ? PreviewControl("CloudQuery") : null);
                    Press("HideHub");
                    WaitFor(process, "all tools hidden", w => PreviewControl("CloudQuery") is null && PreviewControl("OverlayClock") is null ? FindById(w, "PreviewGameOverlay") : null);
                    ShowBar();
                    Assert.Equal(keyword, CloudQuery().Current.Value);
                    foreach (var id in new[] { "TimerStart", "BrowserAddress", "OverlayClock", "LatencyBall", "KeepBall", "OverlayVolume" }) Assert.Null(PreviewControl(id));
                    SwitchWidget("ClockWidget");
                    var clockAfter = HostOf(WaitFor(process, "reopen clock at last position", _ => PreviewControl("OverlayClock"))).Current.BoundingRectangle;
                    Assert.InRange(Math.Abs(clockBefore.X-clockAfter.X) + Math.Abs(clockBefore.Y-clockAfter.Y), 0, 2);
                    Press("RemoveClock");
                    Invoke(WaitFor(process, "end preview", _ => PreviewControl("CloseGameOverlay")));
                    WaitFor(process, "preview dismissed", w => PreviewControl("CloseGameOverlay") is null && PreviewControl("CloudQuery") is null && PreviewControl("LatencyBall") is null ? FindById(w, "QuickPerfButton") : null);
                    var snapshot = new Utility.OverlayLayoutStore(Path.Combine(directory, "OverlayLayout.preview.json"));
                    var lastClock = snapshot.Get("Clock");
                    Assert.NotNull(lastClock);
                    Assert.False(lastClock.Enabled);
                    Assert.InRange(Math.Abs(lastClock.X + System.Windows.SystemParameters.WorkArea.Left - clockBefore.Left), 0, 3);
                    Assert.InRange(Math.Abs(lastClock.Y + System.Windows.SystemParameters.WorkArea.Top - clockBefore.Top), 0, 3);
                    var performance = WaitFor(process, "performance shortcut",
                        window => FindById(window, "QuickPerfButton"));
                    Assert.IsType<InvokePattern>(performance.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    WaitFor(process, "performance flag table", window =>
                    {
                        var table = FindById(window, "FlagDetails");
                        return table?.TryGetCurrentPattern(GridPattern.Pattern, out object pattern) == true &&
                            pattern is GridPattern grid && grid.Current.RowCount > 0 ? table : null;
                    });
                }
                finally
                {
                    StopLauncher(process);
                }

                // 原测试进程退出后才改动临时配置，避免影响其他页面及深色截图。
                if (PackageDir is not null && Environment.GetEnvironmentVariable("LUCKSTRAP_UI_SHOTS") is { Length: > 0 })
                {
                    File.WriteAllText(Path.Combine(directory, "Settings.json"), System.Text.Json.JsonSerializer.Serialize(new
                    {
                        Locale = "zh-CN", CheckForUpdates = false, ShowFriends = false, AutoDayNight = false,
                        Theme = Enums.Theme.Light, ThemeStyle = "Paper", AccentColor = "#0078D4",
                        BackdropMode = Enums.BackdropMode.Solid
                    }));
                    using var light = StartLauncher(Path.Combine(directory, "Luckstrap.exe"));
                    try
                    {
                        var preview = WaitFor(light, "浅色悬浮窗入口", w => FindById(w, "PreviewGameOverlay"));
                        CaptureWindow(light, "14-home-light");
                        Invoke(preview);
                        VerifyToolbar(light);
                        VerifyMusicPlayer(light, mini: true);
                        CaptureWindow(light, "14-toolbar-time-light", "CloseGameOverlay");
                        CaptureWindow(light, "14-music-mini-light", "MusicExpand");
                        Invoke(WaitFor(light, "重新展开音乐窗", w => FindById(w, "MusicExpand")));
                        VerifyMusicPlayer(light, mini: false);
                        var restored = WaitFor(light, "重启后恢复云端默认页", w => FindById(w, "CloudQuery"));
                        Assert.Empty(Assert.IsType<ValuePattern>(restored.GetCurrentPattern(ValuePattern.Pattern)).Current.Value);
                        CaptureWindow(light, "14-music-expanded-light", "MusicCollapse");
                        var layout = Path.Combine(directory, "OverlayLayout.preview.json");
                        var remembered = new Utility.OverlayLayoutStore(layout);
                        Assert.True(remembered.Get("Music")?.Enabled);
                        Assert.False(remembered.Get("Clock")?.Enabled);
                        Assert.DoesNotContain("星空", File.ReadAllText(layout));
                        Assert.False(File.Exists(Path.Combine(directory, "OverlayLayout.json")));
                        var rememberedClock = remembered.Get("Clock");
                        Assert.NotNull(rememberedClock);
                        var restoredSwitch = WaitFor(light, "restore closed clock on request", w => FindById(w, "ClockWidget"));
                        Assert.IsType<TogglePattern>(restoredSwitch.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
                        var movedClock = HostOf(WaitFor(light, "moved clock on next launch", w => FindById(w, "OverlayClock")));
                        var area = System.Windows.SystemParameters.WorkArea;
                        var restoredBounds = movedClock.Current.BoundingRectangle;
                        Assert.InRange(Math.Abs(restoredBounds.X - area.Left - rememberedClock.X), 0, 3);
                        Assert.InRange(Math.Abs(restoredBounds.Y - area.Top - rememberedClock.Y), 0, 3);
                        var volumeSwitch = WaitFor(light, "浅色音量入口", w => FindById(w, "VolumeWidget"));
                        var volumeToggle = Assert.IsType<TogglePattern>(volumeSwitch.GetCurrentPattern(TogglePattern.Pattern));
                        Assert.Equal(ToggleState.Off, volumeToggle.Current.ToggleState);
                        volumeToggle.Toggle();
                        VerifyPreviewVolume(light, "14-game-volume-light");
                        void ToggleOnLight(string id)
                        {
                            var button = WaitFor(light, id, w => FindById(w, id));
                            Assert.IsType<TogglePattern>(button.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
                        }
                        ToggleOnLight("KeepVolume");
                        ToggleOnLight("KeepClock");
                        ToggleOnLight("BrowserWidget");
                        ToggleOnLight("KeepBrowser");
                        Invoke(WaitFor(light, "关闭浅色悬浮窗", w => FindById(w, "CloseGameOverlay")));

                        AutomationElement? Visible(string id) => FindVisibleControl(light, id);
                        Invoke(WaitFor(light, "结束预览后从标题栏打开播放器", w =>
                            Visible("CloseGameOverlay") is null && Visible("KeepMusic") is null && Visible("OverlayVolume") is null
                                ? FindById(w, "MusicHeaderButton") : null));
                        VerifyMusicPlayer(light, mini: false);
                        foreach (var id in new[] { "MusicWidget", "HideHub", "OverlayVolume", "OverlayClock", "BrowserAddress" })
                            Assert.Null(Visible(id));
                        Invoke(WaitFor(light, "独立播放器切至本地曲库", w => FindById(w, "LocalSource")));
                        WaitFor(light, "浅色曲库", w => FindById(w, "MusicAdd"));
                        Assert.NotNull(Visible("MusicLibraryList"));
                        CaptureWindow(light, "14-music-library-standalone-light", "MusicCollapse");
                        Invoke(WaitFor(light, "缩小独立播放器", w => FindById(w, "MusicCollapse")));
                        VerifyMusicPlayer(light, mini: true);
                        Assert.Null(Visible("HideHub"));
                        Invoke(WaitFor(light, "关闭独立播放器", w => FindById(w, "RemoveMusic")));
                        WaitFor(light, "独立播放器关闭后只剩主界面", w =>
                            Visible("MusicExpand") is null && Visible("KeepMusic") is null && Visible("HideHub") is null
                                ? FindById(w, "MusicHeaderButton") : null);
                        foreach (var id in new[] { "OverlayVolume", "OverlayClock", "BrowserAddress" }) Assert.Null(Visible(id));
                        Invoke(WaitFor(light, "显式打开工具条恢复已锁定窗口", w => FindById(w, "PreviewGameOverlay")));
                        foreach (var id in new[] { "OverlayVolume", "OverlayClock", "BrowserAddress" })
                            WaitFor(light, id, _ => Visible(id));
                        Assert.Null(Visible("KeepMusic"));
                        Invoke(WaitFor(light, "结束恢复验证", w => FindById(w, "CloseGameOverlay")));
                    }
                    finally
                    {
                        StopLauncher(light);
                    }
                }
            }
            catch (TimeoutException ex)
            {
                string logDirectory = Path.Combine(directory, "Logs");
                var log = Directory.Exists(logDirectory)
                    ? Directory.EnumerateFiles(logDirectory, "*.log").FirstOrDefault()
                    : null;
                string tail = log is null ? "No launcher log was created." : String.Join(Environment.NewLine, File.ReadLines(log).TakeLast(28));
                throw new TimeoutException(ex.Message + Environment.NewLine + tail, ex);
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(App.UninstallKey, throwOnMissingSubKey: false);
                Directory.Delete(directory, recursive: true);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private static void AssertOverlaySize(AutomationElement window, int width, int height)
        {
            double scale = GetDpiForWindow(new IntPtr(window.Current.NativeWindowHandle)) / 96d;
            var bounds = window.Current.BoundingRectangle;
            Assert.True(Math.Abs(bounds.Width / scale - width) <= 10 && Math.Abs(bounds.Height / scale - height) <= 6,
                $"{window.Current.Name} 应约为 {width}×{height} DIP，实际为 {bounds}，缩放 {scale}");
        }

        private static void VerifyToolbar(Process process)
        {
            var clock = WaitFor(process, "工具条显示当前 HH:mm", w =>
            {
                var button = FindById(w, "ClockWidget");
                if (button is null) return null;
                // WPF 有时会把模板中的文本合并进复选框的自动化节点。
                var time = FindById(button, "ToolbarTime");
                var value = time?.Current.Name ?? button.Current.HelpText;
                return time?.Current.IsOffscreen != true && value == DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) ? button : null;
            });
            var bar = HostOf(clock);
            Assert.Contains("Luckstrap", bar.Current.Name);
            AssertOverlaySize(bar, 330, 38);
            var row = clock.Current.BoundingRectangle;
            double center = row.Top + row.Height / 2;
            foreach (var id in new[] { "MusicWidget", "BrowserWidget", "BallWidget", "TimerWidget", "VolumeWidget", "ResetLayout", "HideHub", "CloseGameOverlay" })
            {
                var control = WaitFor(process, id, _ => FindById(bar, id));
                var rect = control.Current.BoundingRectangle;
                Assert.True(rect.Top < center && rect.Bottom > center && rect.Width > 0, $"{id} 未与时钟同行：{rect}");
                Assert.False(String.IsNullOrWhiteSpace(control.Current.Name), $"{id} 缺少无障碍名称");
            }
        }

        private static void VerifyPreviewVolume(Process process, string shot)
        {
            var slider = WaitFor(process, "独立游戏音量", w => FindById(w, "OverlayVolume"));
            var window = HostOf(slider);
            AssertOverlaySize(window, 260, 112);
            Assert.Equal(ControlType.Slider, slider.Current.ControlType);
            var volume = Assert.IsType<RangeValuePattern>(slider.GetCurrentPattern(RangeValuePattern.Pattern));
            Assert.Equal(0, volume.Current.Minimum);
            Assert.Equal(100, volume.Current.Maximum);
            void CheckValue(int value) => WaitFor(process, $"预览音量 {value}%", _ =>
                volume.Current.Value == value && FindById(window, "OverlayVolumePercent")?.Current.Name == $"{value}%" ? slider : null);
            var mute = WaitFor(process, "预览静音", _ => FindById(window, "OverlayVolumeMute"));
            var press = Assert.IsType<InvokePattern>(mute.GetCurrentPattern(InvokePattern.Pattern));
            volume.SetValue(37);
            CheckValue(37);
            press.Invoke();
            CheckValue(0);
            press.Invoke();
            CheckValue(37);
            if (PackageDir is not null) CaptureWindow(process, shot, "OverlayVolume");
        }

        private static void VerifyMusicPlayer(Process process, bool mini, bool locked = false)
        {
            string action = mini ? "MusicExpand" : "MusicCollapse";
            // UI Automation can expose the target button before the native window
            // finishes its resize. Verify both the control and its final host bounds.
            int width = mini ? 332 : 640, height = mini ? 176 : 460;
            var button = WaitFor(process, $"{action} in a {width}×{height} player", w =>
            {
                var target = FindById(w, action);
                if (target is not { Current.IsOffscreen: false }) return null;
                var host = HostOf(target);
                double scale = GetDpiForWindow(new IntPtr(host.Current.NativeWindowHandle)) / 96d;
                var bounds = host.Current.BoundingRectangle;
                return scale > 0 && Math.Abs(bounds.Width / scale - width) <= 10 &&
                    Math.Abs(bounds.Height / scale - height) <= 6 ? target : null;
            });
            var player = HostOf(button);
            AssertOverlaySize(player, width, height);
            var keep = WaitFor(process, "音乐窗口锁", _ => FindById(player, "KeepMusic"));
            var pin = Assert.IsType<TogglePattern>(keep.GetCurrentPattern(TogglePattern.Pattern));
            Assert.Equal(locked ? ToggleState.On : ToggleState.Off, pin.Current.ToggleState);
            if (mini)
            {
                foreach (var id in new[] { "MusicCollapse", "CloudSource", "LocalSource", "QueueSource", "CloudQuery", "CloudSearch", "MusicQueueList", "MusicLibraryList", "MusicAdd", "MusicMode" })
                    Assert.False(FindById(player, id) is { Current.IsOffscreen: false }, $"迷你模式不应显示 {id}");
            }
            else
            {
                Assert.False(FindById(player, "MusicExpand") is { Current.IsOffscreen: false });
                foreach (var id in new[] { "CloudSource", "LocalSource", "QueueSource", "MusicMode" })
                    WaitFor(process, id, _ => FindById(player, id));
            }
            var title = WaitFor(process, "常驻曲名", _ => FindById(player, "MiniTrackTitle"));
            Assert.False(String.IsNullOrWhiteSpace(title.Current.Name));
            Assert.True(FindById(player, "MusicSeek") is { Current.IsOffscreen: false, Current.IsEnabled: false } seek &&
                seek.Current.ControlType == ControlType.Slider, "空队列应显示禁用的进度条");
            Assert.True(FindById(player, "MusicToggle") is { Current.IsOffscreen: false, Current.IsEnabled: false }, "空队列应显示禁用的播放按钮");
            var volume = WaitFor(process, "播放器音量", _ => FindById(player, "MusicVolume"));
            Assert.True(player.Current.BoundingRectangle.Contains(volume.Current.BoundingRectangle),
                "Player controls must remain inside the actual native window after switching views");
        }

        // Drive the published Chinese app, not the WPF views in the test process.
        private static void VerifyDesktopRoutes(Process process)
        {
            AutomationElement Visible(string id) => WaitFor(process, id, w => FindById(w, id));
            void Click(AutomationElement button) => Assert.IsType<InvokePattern>(button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            void Rail(string id)
            {
                var item = Visible(id);
                Assert.IsType<SelectionItemPattern>(item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            }
            void Home()
            {
                Rail("RailLaunch");
                Visible("LaunchRobloxButton");
            }
            void SelectedTab(string name)
            {
                WaitFor(process, "selected tab: " + name, w =>
                {
                    var tabs = FindById(w, "HubTabs");
                    var tab = tabs?.FindFirst(TreeScope.Descendants, new AndCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                        new PropertyCondition(AutomationElement.NameProperty, name)));
                    return tab?.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var p) == true &&
                        p is SelectionItemPattern selection && selection.Current.IsSelected ? tab : null;
                });
            }

            Visible("HomeBackdropCombo");
            CaptureWindow(process, "01-home");
            // A clean machine must reach the Studio installer without starting a download.
            Click(Visible("LaunchStudioButton"));
            SelectedTab("工作室");
            Assert.Equal("安装工作室", WaitFor(process, "Studio installer action", w => FindByName(w, "安装工作室")).Current.Name);
            CaptureWindow(process, "08-studio");
            // Simulate installation by a second process. No update of the launcher's in-memory state.
            var versions = Path.Combine(Path.GetDirectoryName(process.MainModule!.FileName)!, "Versions");
            var studio = StudioInstallationTests.CreateStudio(versions);
            WaitFor(process, "Studio detects install without reopening the page", w => FindByName(w, "启动工作室"));
            CaptureWindow(process, "08-studio-installed");
            Home();
            WaitFor(process, "Studio launch on Home", w => FindById(w, "LaunchStudioButton") is { } b && b.Current.Name.StartsWith("启动") ? b : null);
            File.Delete(studio);
            WaitFor(process, "Studio uninstall detected", w => FindById(w, "LaunchStudioButton") is { } b && b.Current.Name.StartsWith("安装") ? b : null);
            StudioInstallationTests.CreateStudio(versions);
            WaitFor(process, "Studio reinstall detected on Home", w => FindById(w, "LaunchStudioButton") is { } b && b.Current.Name.StartsWith("启动") ? b : null);
            CaptureWindow(process, "01-studio-ready");
            File.Delete(studio);
            var fullWidth = Visible("LaunchRobloxButton").Current.BoundingRectangle.Width;
            Click(Visible("FriendsHeaderButton"));
            Visible("CompactSearchBox");
            CaptureWindow(process, "02-sidebar");
            var bounds = AutomationElement.FromHandle(process.MainWindowHandle).Current.BoundingRectangle;
            // The drawer disables the page below it. Measure without requiring it to be enabled.
            var underlying = FindById(AutomationElement.FromHandle(process.MainWindowHandle), "LaunchRobloxButton");
            Assert.NotNull(underlying);
            var withFriends = underlying.Current.BoundingRectangle.Width;
            if (bounds.Width < 1160) Assert.Equal(fullWidth, withFriends, 1);
            else Assert.True(withFriends < fullWidth);
            Click(Visible("FriendsHeaderButton"));
            WaitFor(process, "sidebar collapsed", w => FindById(w, "CompactSearchBox") is { Current.IsOffscreen: false } ? null : FindById(w, "QuickCustomProfiles"));
            Click(Visible("QuickCustomProfiles"));
            Visible("ProfileList");
            CaptureWindow(process, "03-custom-profiles");
            Home();
            Click(Visible("QuickLibrary"));
            SelectedTab("快速启动");
            Visible("ResultBox");
            CaptureWindow(process, "04-library");
            Home();
            Click(Visible("QuickServers"));
            SelectedTab("区服选择");
            Visible("RegionBox");
            Home();
            Click(WaitFor(process, "appearance shortcut", w => FindByName(w, "进入外观工坊")));
            Visible("RbLiquidGlass");
            CaptureWindow(process, "05-appearance");
            Click(Visible("FriendsHeaderButton"));
            Visible("CompactSearchBox");
            Rail("RailFriends");
            Visible("FriendSearchBox");
            WaitFor(process, "no duplicate sidebar on Friends", w => FindById(w, "CompactSearchBox") is { Current.IsOffscreen: false } ? null : FindById(w, "FriendSearchBox"));
            Rail("RailAccounts");
            Visible("CurrentName");
            Rail("RailSettings");
            Visible("FilterBox");
            CaptureWindow(process, "06-settings");
            Click(Visible("SettingsPage_bootstrapper"));
            Visible("BehaviourConfirmLaunch");
            CaptureWindow(process, "06-advanced");
            Click(Visible("BackToSettings"));
            Visible("SettingsLanguage");
            Click(Visible("SettingsCategory_appearance"));
            var autoDayNight = Assert.IsType<TogglePattern>(Visible("SettingsAutoDayNight").GetCurrentPattern(TogglePattern.Pattern));
            Assert.Equal(ToggleState.Off, autoDayNight.Current.ToggleState);
            Visible("SettingsShowFriends");
            Click(Visible("SettingsCategory_integration"));
            Visible("SettingsActivityTracking");
            var independent = Visible("SettingsGameOverlay");
            var separateToggle = Assert.IsType<TogglePattern>(independent.GetCurrentPattern(TogglePattern.Pattern));
            Assert.Equal(ToggleState.On, separateToggle.Current.ToggleState);
            var tracking = Assert.IsType<TogglePattern>(Visible("SettingsActivityTracking").GetCurrentPattern(TogglePattern.Pattern));
            bool wasTracking = tracking.Current.ToggleState == ToggleState.On;
            if (wasTracking) tracking.Toggle();
            WaitFor(process, "music and FPS enabled independently of server tracking", w => FindById(w, "SettingsServerOverlay") is { Current.IsEnabled: true } && FindById(w, "SettingsShowServerDetails") is { Current.IsEnabled: false } ? FindById(w, "SettingsGameOverlay") : null);
            Assert.Equal(ToggleState.On, separateToggle.Current.ToggleState);
            if (wasTracking) tracking.Toggle();
            CaptureWindow(process, "09-integrations");
            Click(Visible("SettingsCategory_general"));
            var confirm = Visible("SettingsConfirmLaunch");
            var toggle = Assert.IsType<TogglePattern>(confirm.GetCurrentPattern(TogglePattern.Pattern));
            Assert.Equal(ToggleState.Off, toggle.Current.ToggleState);
            toggle.Toggle();
            Click(Visible("SaveButton"));
            WaitFor(process, "save completion", w => FindById(w, "SaveButton") is { Current.IsEnabled: false } ? FindById(w, "FilterBox") : null);
            var file = Path.Combine(Path.GetDirectoryName(process.MainModule!.FileName)!, "Settings.json");
            using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            Assert.True(saved.RootElement.GetProperty("ConfirmLaunches").GetBoolean());
            foreach (var (name, target) in new[] {
                ("快速启动", "ResultBox"), ("收藏游戏", "InputBox"), ("游戏快捷方式", "PickBox"),
                ("启动器快捷方式", ""), ("工作室", "StateText"), ("区服选择", "RegionBox"), ("最近玩过", "EmptyText") })
            {
                Rail("RailTools");
                var button = WaitFor(process, "tool: " + name, w => w.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.NameProperty, name))));
                if (name == "快速启动") CaptureWindow(process, "07-tools");
                Click(button);
                SelectedTab(name);
                if (target.Length > 0) Visible(target);
                else WaitFor(process, "launcher shortcut settings", w => FindByName(w, "快捷方式"));
            }
            Home();
        }

        // Only the launched application's window on a clean hosted runner, never the desktop.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);

        private static AutomationElement HostOf(AutomationElement node)
        {
            while (node.Current.NativeWindowHandle == 0)
                node = TreeWalker.RawViewWalker.GetParent(node) ?? throw new InvalidOperationException("Control has no window");
            return AutomationElement.FromHandle(new IntPtr(node.Current.NativeWindowHandle));
        }

        private static void CaptureWindow(Process process, string name, string? controlId = null)
        {
            if (Environment.GetEnvironmentVariable("LUCKSTRAP_UI_SHOTS") is not { Length: > 0 } folder) return;
            Directory.CreateDirectory(folder);
            Thread.Sleep(400); // Let the 220 ms page transition and layout complete.
            process.Refresh();
            var handle = process.MainWindowHandle;
            if (controlId is not null)
            {
                var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id));
                var target = windows.Cast<AutomationElement>().Single(w => FindById(w, controlId) is { Current.IsOffscreen: false });
                // The owned WPF popup may be a descendant of the owner in the UIA tree.
                var control = FindById(target, controlId)!;
                handle = new IntPtr(HostOf(control).Current.NativeWindowHandle);
            }
            var window = AutomationElement.FromHandle(handle);
            Assert.Equal(process.Id, window.Current.ProcessId);
            var bounds = window.Current.BoundingRectangle;
            if (controlId == "CloseGameOverlay")
            {
                Assert.Contains("Luckstrap", window.Current.Name);
                AssertOverlaySize(window, 330, 38);
            }
            else if (controlId is "MusicCollapse" or "KeepMusic") AssertOverlaySize(window, 640, 460);
            else if (controlId == "MusicExpand") AssertOverlaySize(window, 332, 176);
            else if (controlId == "BrowserAddress") Assert.InRange(bounds.Width, 500, 1100);
            else if (controlId is not null) Assert.InRange(bounds.Width, 48, controlId == "LatencyBall" ? 130 : 600);
            using var image = new System.Drawing.Bitmap((int)bounds.Width, (int)bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var graphics = System.Drawing.Graphics.FromImage(image))
            {
                var dc = graphics.GetHdc();
                try { Assert.True(PrintWindow(handle, dc, 2), "Could not capture " + name); }
                finally { graphics.ReleaseHdc(dc); }
            }
            image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            if (name is "01-home" or "14-home-light" || controlId is "CloseGameOverlay" or "MusicExpand" or "MusicCollapse" or "KeepMusic" or "OverlayVolume")
            {
                // 标题栏中央是空白拖动区；单行工具条则采样图标上方，避开按钮强调色。
                int y = controlId == "CloseGameOverlay" ? image.Height / 16 : 24;
                var background = image.GetPixel(image.Width / 2, y);
                bool light = name.EndsWith("-light", StringComparison.Ordinal);
                Assert.True(light ? background.GetBrightness() > .70f : background.GetBrightness() < .32f,
                    $"{name} 主背景明暗异常：{background}");
                int spread = Math.Max(background.R, Math.Max(background.G, background.B)) - Math.Min(background.R, Math.Min(background.G, background.B));
                Assert.True(spread <= 16, $"{name} 主背景偏色：{background}");
            }
        }

        private static string? PackageDir => Environment.GetEnvironmentVariable("LUCKSTRAP_DESKTOP_DIR");
        private static string LauncherPath => PackageDir is { } package ? Path.Combine(package, "Luckstrap.exe") : Path.Combine(
            Environment.GetEnvironmentVariable("GITHUB_WORKSPACE")!, "Bloxstrap", "bin",
            "Release", "net10.0-windows", "Luckstrap.exe");

        private static void AssertCleanRunner()
        {
            using var key = Registry.CurrentUser.OpenSubKey(App.UninstallKey);
            Assert.Null(key);
        }

        private static Process StartLauncher(string? installed = null)
        {
            Assert.True(File.Exists(LauncherPath), $"CI launcher is missing: {LauncherPath}");
            string launcher = installed ?? LauncherPath;
            return Process.Start(new ProcessStartInfo(launcher, PackageDir is null ? "-menu" : String.Empty)
            {
                WorkingDirectory = Path.GetDirectoryName(launcher)!,
                UseShellExecute = false
            }) ?? throw new InvalidOperationException("Could not start the launcher.");
        }

        private static void StopLauncher(Process process)
        {
            if (!process.HasExited)
                process.Kill();

            Assert.True(process.WaitForExit(10_000), "The UI test launcher process did not exit.");
        }

        private static AutomationElement WaitFor(Process process, string description,
            Func<AutomationElement, AutomationElement?> find)
        {
            var elapsed = Stopwatch.StartNew();
            string windowTitle = "";
            while (elapsed.Elapsed < TimeSpan.FromSeconds(45))
            {
                process.Refresh();
                Assert.False(process.HasExited, $"Launcher exited before showing {description}.");
                // MainWindowHandle can refer to an untitled helper after an owned overlay closes.
                // Match the requested control in visible windows of this launcher process only.
                var roots = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id));
                var titles = new List<string>();
                foreach (AutomationElement window in roots)
                {
                    try
                    {
                        if (window.Current.IsOffscreen) continue;
                        titles.Add($"{window.Current.Name} ({window.Current.ClassName})");
                        var element = find(window);
                        if (element is not null && element.Current.ProcessId == process.Id &&
                            element.Current.IsEnabled && !element.Current.IsOffscreen)
                            return element;
                    }
                    catch (ElementNotAvailableException)
                    {
                        // Navigation can replace WPF automation peers while polling.
                    }
                }
                windowTitle = String.Join(", ", titles);

                Thread.Sleep(150);
            }

            throw new TimeoutException($"Could not find {description}. Last window title: '{windowTitle}'.");
        }

        private static AutomationElement? FindVisibleControl(Process process, string id)
        {
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id));
            foreach (AutomationElement top in windows)
            {
                var target = FindById(top, id);
                if (target is not null && !target.Current.IsOffscreen) return target;
            }
            return null;
        }

        private static AutomationElement? FindById(AutomationElement root, string id) =>
            root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));

        private static AutomationElement? FindByName(AutomationElement root, string name) =>
            root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
    }
}
