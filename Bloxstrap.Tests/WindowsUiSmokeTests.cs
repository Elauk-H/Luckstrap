using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using Microsoft.Win32;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class HostedWindowsUiFactAttribute : FactAttribute
    {
        public HostedWindowsUiFactAttribute()
        {
            if (!OperatingSystem.IsWindows() ||
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted" ||
                Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME") != "pull_request")
            {
                Skip = "Requires a fresh GitHub-hosted Windows pull-request runner.";
            }
        }
    }

    public class WindowsUiSmokeTests
    {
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
                        """{"Locale":"zh-CN","CheckForUpdates":false,"ShowFriends":false}""");
                File.WriteAllText(Path.Combine(directory, "State.json"), "{}");
                File.WriteAllText(Path.Combine(directory, "RobloxState.json"), "{}");

                // An installed launcher has a FastFlag file. Without it, startup opens a modal warning.
                string clientSettings = Path.Combine(directory, "Modifications", "ClientSettings");
                Directory.CreateDirectory(clientSettings);
                File.WriteAllText(Path.Combine(clientSettings, "ClientAppSettings.json"), "{}");

                using (var key = Registry.CurrentUser.CreateSubKey(App.UninstallKey))
                    key.SetValue("InstallLocation", directory);

                using var process = StartLauncher(PackageDir is null ? null : Path.Combine(directory, "Luckstrap.exe"));
                try
                {
                    WaitFor(process, "home launch button", window => FindById(window, "LaunchRobloxButton"));
                    // WPF-UI NavigationItem derives from ButtonBase without an automation peer, so it exposes
                    // no InvokePattern. Use the home page quick button (a real Button) that opens the same page.
                    AutomationElement? PreviewControl(string id)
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
                    void Invoke(AutomationElement button) => Assert.IsType<InvokePattern>(button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    foreach (var id in new[] { "QuickLibrary", "QuickServers", "QuickCustomProfiles" })
                        WaitFor(process, id, w => FindById(w, id));
                    var preview = WaitFor(process, "preview button", w => FindById(w, "PreviewOverlayButton"));
                    if (PackageDir is not null) Assert.Equal("预览悬浮窗", preview.Current.Name);
                    Invoke(preview);
                    var collapse = WaitFor(process, "preview panel", _ => PreviewControl("CollapseButton"));
                    var rejoin = PreviewControl("RejoinButton");
                    Assert.NotNull(rejoin);
                    Assert.False(rejoin.Current.IsEnabled);
                    Invoke(collapse);
                    Invoke(WaitFor(process, "latency ball", _ => PreviewControl("LatencyBall")));
                    Invoke(WaitFor(process, "preview close", _ => PreviewControl("DismissOverlay")));
                    WaitFor(process, "preview dismissed", w => PreviewControl("DismissOverlay") is null && PreviewControl("LatencyBall") is null ? FindById(w, "QuickPerfButton") : null);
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
                if (process.MainWindowHandle != IntPtr.Zero)
                {
                    try
                    {
                        var window = AutomationElement.FromHandle(process.MainWindowHandle);
                        windowTitle = window.Current.Name;
                        var element = find(window);
                        if (element is not null && element.Current.IsEnabled && !element.Current.IsOffscreen)
                            return element;
                    }
                    catch (ElementNotAvailableException)
                    {
                        // Navigation can replace WPF automation peers while polling.
                    }
                }

                Thread.Sleep(150);
            }

            throw new TimeoutException($"Could not find {description}. Last window title: '{windowTitle}'.");
        }

        private static AutomationElement? FindById(AutomationElement root, string id) =>
            root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));

        private static AutomationElement? FindByName(AutomationElement root, string name) =>
            root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
    }
}
