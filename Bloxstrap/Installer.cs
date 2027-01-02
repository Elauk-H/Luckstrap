using System.Windows;
using Microsoft.Win32;

namespace Bloxstrap
{
    internal class Installer
    {
        /// <summary>
        /// Should this version automatically open the release notes page?
        /// Recommended for major updates only.
        /// </summary>
        private const bool OpenReleaseNotes = false;

        private static string DesktopShortcut => Path.Combine(Paths.Desktop, $"{App.ProjectName}.lnk");

        private static string StartMenuShortcut => Path.Combine(Paths.WindowsStartMenu, $"{App.ProjectName}.lnk");

        public string InstallLocation = Path.Combine(Paths.LocalAppData, App.ProjectDataFolder);

        public bool ExistingDataPresent => File.Exists(Path.Combine(InstallLocation, "Settings.json"));

        public bool CreateDesktopShortcuts = true;

        public bool CreateStartMenuShortcuts = true;

        public bool EnableAnalytics = true;

        public bool IsImplicitInstall = false;

        public string InstallLocationError { get; set; } = "";

        public void DoInstall(IProgress<int>? progress = null)
        {
            const string LOG_IDENT = "Installer::DoInstall";

            App.Logger.WriteLine(LOG_IDENT, "Beginning installation");

            // should've been created earlier from the write test anyway
            progress?.Report(1);
            Directory.CreateDirectory(InstallLocation);

            Paths.Initialize(InstallLocation);

            if (!IsImplicitInstall)
            {
                Filesystem.AssertReadOnly(Paths.Application);

                try
                {
                    if (App.IsFolderBuild)
                        CopyPayloadFolder(Paths.Process);
                    else
                        Filesystem.InstallSingleFile(Paths.Process, Paths.Application);
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, "Could not overwrite executable");
                    App.Logger.WriteException(LOG_IDENT, ex);

                    if (progress is not null)
                        throw new IOException(Strings.Installer_Install_CannotOverwrite, ex);

                    Frontend.ShowMessageBox(Strings.Installer_Install_CannotOverwrite, MessageBoxImage.Error);
                    App.Terminate(ErrorCode.ERROR_INSTALL_FAILURE);
                }
            }

            progress?.Report(2);
            using (var uninstallKey = Registry.CurrentUser.CreateSubKey(App.UninstallKey))
            {
                uninstallKey.SetInstallValue(progress is not null, "DisplayIcon", $"{Paths.Application},0");
                uninstallKey.SetInstallValue(progress is not null, "DisplayName", App.ProjectName);

                uninstallKey.SetInstallValue(progress is not null, "DisplayVersion", App.Version);

                if (uninstallKey.GetValue("InstallDate") is null)
                    uninstallKey.SetInstallValue(progress is not null, "InstallDate", DateTime.Now.ToString("yyyyMMdd"));

                uninstallKey.SetInstallValue(progress is not null, "InstallLocation", Paths.Base);
                uninstallKey.SetInstallValue(progress is not null, "NoRepair", 1);
                uninstallKey.SetInstallValue(progress is not null, "Publisher", App.ProjectOwner);
                uninstallKey.SetInstallValue(progress is not null, "ModifyPath", $"\"{Paths.Application}\" -settings");
                uninstallKey.SetInstallValue(progress is not null, "QuietUninstallString", $"\"{Paths.Application}\" -uninstall -quiet");
                uninstallKey.SetInstallValue(progress is not null, "UninstallString", $"\"{Paths.Application}\" -uninstall");
                uninstallKey.SetInstallValue(progress is not null, "HelpLink", App.ProjectHelpLink);
                uninstallKey.SetInstallValue(progress is not null, "URLInfoAbout", App.ProjectSupportLink);
                uninstallKey.SetInstallValue(progress is not null, "URLUpdateInfo", App.ProjectDownloadLink);
            }

            // only register player, for the scenario where the user installs bloxstrap, closes it,
            // and then launches from the website expecting it to work
            // studio can be implicitly registered when it's first launched manually
            WindowsRegistry.RegisterPlayerForInstall(progress is not null);

            progress?.Report(3);
            if (CreateDesktopShortcuts)
                Shortcut.Create(Paths.Application, "", DesktopShortcut, progress is not null);

            if (CreateStartMenuShortcuts)
                Shortcut.Create(Paths.Application, "", StartMenuShortcut, progress is not null);

            // existing configuration persisting from an earlier install
            progress?.Report(4);
            App.Settings.Load(false);
            App.State.Load(false);
            App.FastFlags.Load(false);

            App.Settings.Prop.EnableAnalytics = EnableAnalytics;

            if (App.IsStudioVisible)
                WindowsRegistry.RegisterStudio(progress is not null);

            App.Settings.Save();

            App.Logger.WriteLine(LOG_IDENT, "Installation finished");

            if (!IsImplicitInstall)
                App.SendStat("installAction", "install");
        }

        /// <summary>
        /// lite-folder 是多文件发布，光复制 exe 装完起不来 —— 旁边的 dll 才是它的依赖
        /// </summary>
        private static void CopyPayloadFolder(string processPath)
        {
            string? sourceDir = Path.GetDirectoryName(processPath);

            if (String.IsNullOrEmpty(sourceDir))
                return;

            Filesystem.CopyPayloadFolder(sourceDir, Paths.Base);
        }

        private bool ValidateLocation()
        {
            // prevent from installing to the root of a drive
            if (InstallLocation.Length <= 3)
                return false;

            // unc path, just to be safe
            if (InstallLocation.StartsWith("\\\\"))
                return false;

            if (InstallLocation.StartsWith(Path.GetTempPath(), StringComparison.InvariantCultureIgnoreCase)
                || InstallLocation.Contains("\\Temp\\", StringComparison.InvariantCultureIgnoreCase))
                return false;

            // prevent from installing to a onedrive folder
            if (InstallLocation.Contains("OneDrive", StringComparison.InvariantCultureIgnoreCase))
                return false;

            // prevent from installing to an essential user profile folder (e.g. Documents, Downloads, Contacts idk)
            if (String.Compare(Directory.GetParent(InstallLocation)?.FullName, Paths.UserProfile, StringComparison.InvariantCultureIgnoreCase) == 0)
                return false;

            // prevent from installing into the program files folder
            if (InstallLocation.Contains("Program Files"))
                return false;

            return true;
        }

        public bool CheckInstallLocation()
        {
            if (string.IsNullOrEmpty(InstallLocation))
            {
                InstallLocationError = Strings.Menu_InstallLocation_NotSet;
            }
            else if (!ValidateLocation())
            {
                InstallLocationError = Strings.Menu_InstallLocation_CantInstall;
            }
            else
            {
                if (!IsImplicitInstall 
                    && !InstallLocation.EndsWith(App.ProjectName, StringComparison.InvariantCultureIgnoreCase)
                    && Directory.Exists(InstallLocation)
                    && Directory.EnumerateFileSystemEntries(InstallLocation).Any())
                {
                    string suggestedChange = Path.Combine(InstallLocation, App.ProjectName);

                    MessageBoxResult result = Frontend.ShowMessageBox(
                        String.Format(Strings.Menu_InstallLocation_NotEmpty, suggestedChange),
                        MessageBoxImage.Warning,
                        MessageBoxButton.YesNoCancel,
                        MessageBoxResult.Yes
                    );

                    if (result == MessageBoxResult.Yes)
                        InstallLocation = suggestedChange;
                    else if (result == MessageBoxResult.Cancel || result == MessageBoxResult.None)
                        return false;
                }

                try
                {
                    // check if we can write to the directory (a bit hacky but eh)
                    string testFile = Path.Combine(InstallLocation, $"{App.ProjectName}WriteTest.txt");

                    Directory.CreateDirectory(InstallLocation);
                    File.WriteAllText(testFile, "");
                    File.Delete(testFile);
                }
                catch (UnauthorizedAccessException)
                {
                    InstallLocationError = Strings.Menu_InstallLocation_NoWritePerms;
                }
                catch (Exception ex)
                {
                    InstallLocationError = ex.Message;
                }
            }

            return String.IsNullOrEmpty(InstallLocationError);
        }

        public static void DoUninstall(bool keepData)
        {
            const string LOG_IDENT = "Installer::DoUninstall";

            var processes = new List<Process>();
            
            if (!String.IsNullOrEmpty(App.RobloxState.Prop.Player.VersionGuid))
                processes.AddRange(Process.GetProcessesByName(App.RobloxPlayerAppName));

            if (App.IsStudioVisible)
                processes.AddRange(Process.GetProcessesByName(App.RobloxStudioAppName));

            // prompt to shutdown roblox if its currently running
            if (processes.Any())
            {
                var result = Frontend.ShowMessageBox(
                    Strings.Bootstrapper_Uninstall_RobloxRunning,
                    MessageBoxImage.Information,
                    MessageBoxButton.OKCancel,
                    MessageBoxResult.OK
                );

                if (result != MessageBoxResult.OK)
                {
                    App.Terminate(ErrorCode.ERROR_CANCELLED);
                    return;
                }

                try
                {
                    foreach (var process in processes)
                    {
                        process.Kill();
                        process.Close();
                    }
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Failed to close process! {ex}");
                }
            }

            string robloxFolder = Path.Combine(Paths.LocalAppData, "Roblox");
            bool playerStillInstalled = true;
            bool studioStillInstalled = true;

            // check if stock bootstrapper is still installed
            using var playerKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\roblox-player");
            var playerFolder = playerKey?.GetValue("InstallLocation");

            if (playerKey is null || playerFolder is not string)
            {
                playerStillInstalled = false;

                WindowsRegistry.Unregister("roblox");
                WindowsRegistry.Unregister("roblox-player");
            }
            else
            {
                string playerPath = Path.Combine((string)playerFolder, "RobloxPlayerBeta.exe");

                WindowsRegistry.RegisterPlayer(playerPath, "%1");
            }

            using var studioKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\roblox-studio");
            var studioFolder = studioKey?.GetValue("InstallLocation");

            if (studioKey is null || studioFolder is not string)
            {
                studioStillInstalled = false;

                WindowsRegistry.Unregister("roblox-studio");
                WindowsRegistry.Unregister("roblox-studio-auth");

                WindowsRegistry.Unregister("Roblox.Place");
                WindowsRegistry.Unregister(".rbxl");
                WindowsRegistry.Unregister(".rbxlx");
            }
            else
            {
                string studioPath = Path.Combine((string)studioFolder, "RobloxStudioBeta.exe");
                string studioLauncherPath = Path.Combine((string)studioFolder, "RobloxStudioLauncherBeta.exe");

                WindowsRegistry.RegisterStudioProtocol(studioPath, "%1");
                WindowsRegistry.RegisterStudioFileClass(studioPath, "-ide \"%1\"");
            }

            var cleanupSequence = new List<Action>
            {
                () =>
                {
                    foreach (var file in Directory.GetFiles(Paths.Desktop).Where(x => x.EndsWith("lnk")))
                    {
                        var shortcut = ShellLink.Shortcut.ReadFromFile(file);

                        if (shortcut.ExtraData.EnvironmentVariableDataBlock?.TargetUnicode == Paths.Application)
                            File.Delete(file);
                    }
                },

                () => File.Delete(StartMenuShortcut),

                () => Directory.Delete(Paths.Versions, true),
                () => Directory.Delete(Paths.Downloads, true),

                () => File.Delete(App.State.FileLocation)
            };

            if (!keepData)
            {
                cleanupSequence.AddRange(new List<Action>
                {
                    () => Directory.Delete(Paths.Modifications, true),
                    () => Directory.Delete(Paths.Logs, true),

                    () => File.Delete(App.Settings.FileLocation)
                });
            }

            bool deleteFolder = false;

            try
            {
                // 目录读不到按「不删」处理
                deleteFolder = Directory.GetFiles(Paths.Base).Length <= 3;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                App.Logger.WriteLine(LOG_IDENT, "Could not inspect the install folder");
                App.Logger.WriteException(LOG_IDENT, ex);
            }

            if (deleteFolder)
                cleanupSequence.Add(() => Directory.Delete(Paths.Base, true));

            if (!playerStillInstalled && !studioStillInstalled && Directory.Exists(robloxFolder))
                cleanupSequence.Add(() => Directory.Delete(robloxFolder, true));

            cleanupSequence.Add(() => Registry.CurrentUser.DeleteSubKey(App.UninstallKey));

            foreach (var process in cleanupSequence)
            {
                try
                {
                    process();
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Encountered exception when running cleanup sequence (#{cleanupSequence.IndexOf(process)})");
                    App.Logger.WriteException(LOG_IDENT, ex);
                }
            }

            if (Directory.Exists(Paths.Base))
            {
                // this is definitely one of the workaround hacks of all time

                string deleteCommand;

                if (deleteFolder)
                    deleteCommand = $"del /Q \"{Paths.Base}\\*\" && rmdir \"{Paths.Base}\"";
                else
                    deleteCommand = $"del /Q \"{Paths.Application}\"";

                Process.Start(new ProcessStartInfo()
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c timeout 5 && {deleteCommand}",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }

            App.SendStat("installAction", "uninstall");
        }

        public static void HandleUpgrade()
        {
            const string LOG_IDENT = "Installer::HandleUpgrade";

            if (!File.Exists(Paths.Application) || Paths.Process == Paths.Application)
                return;

            // Never treat the SDK host as a Luckstrap upgrade payload.
            if (!String.Equals(Path.GetFileName(Paths.Process), "Luckstrap.exe", StringComparison.OrdinalIgnoreCase) && App.IsFolderBuild)
                return;

            // 2.0.0 downloads updates to <BaseFolder>/Updates so lol
            bool isAutoUpgrade = App.LaunchSettings.UpgradeFlag.Active
                || Paths.Process.StartsWith(Path.Combine(Paths.Base, "Updates"))
                || Paths.Process.StartsWith(Path.Combine(Paths.LocalAppData, "Temp"))
                || Paths.Process.StartsWith(Paths.TempUpdates);

            var existingVer = FileVersionInfo.GetVersionInfo(Paths.Application).ProductVersion;
            var currentVer = FileVersionInfo.GetVersionInfo(Paths.Process).ProductVersion;

            // A folder release may have an identical native apphost but a different managed entry assembly.
            if (MD5Hash.FromFile(Paths.Process) == MD5Hash.FromFile(Paths.Application) &&
                (App.IsFolderBuild ? Filesystem.PayloadMatches(Path.GetDirectoryName(Paths.Process)!, Paths.Base) :
                    !File.Exists(Path.Combine(Paths.Base, "Luckstrap.payload"))))
                return;

            if (currentVer is not null && existingVer is not null && Utilities.CompareVersions(currentVer, existingVer) == VersionComparison.LessThan)
            {
                var result = Frontend.ShowMessageBox(
                    Strings.InstallChecker_VersionLessThanInstalled,
                    MessageBoxImage.Question,
                    MessageBoxButton.YesNo
                );

                if (result != MessageBoxResult.Yes)
                    return;
            }

            // A broken host cannot enter managed code to repair itself. Offer recovery from
            // the complete, separately extracted desktop package and identify the target.
            bool repair = App.Variant == "full-folder" && Filesystem.HasMismatchedDesktopHost(Paths.Base);
            if (!isAutoUpgrade || (repair && !App.LaunchSettings.UpgradeFlag.Active))
            {
                string message = !repair ? Strings.InstallChecker_VersionDifferentThanInstalled :
                    CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"
                    ? $"已安装的主程序与运行库不匹配，可能导致启动时误报缺少 .NET。\n\n是否用当前桌面包修复以下安装？\n{Paths.Base}\n\n仅替换程序组件，保留设置和游戏文件。选“否”仅运行当前版本。"
                    : $"The installed launcher does not match its desktop runtime. This can cause a missing .NET error.\n\nRepair this installation using the current desktop package?\n{Paths.Base}\n\nSettings and game files are preserved. Choose No to run without replacing the installation.";
                var result = Frontend.ShowMessageBox(message, MessageBoxImage.Question, MessageBoxButton.YesNo, MessageBoxResult.No);

                if (result != MessageBoxResult.Yes)
                    return;
            }

            App.Logger.WriteLine(LOG_IDENT, "Doing upgrade");

            Filesystem.AssertReadOnly(Paths.Application);

            // 锁盖住整个拷贝过程
            using (var ipl = new InterProcessLock("AutoUpdater", TimeSpan.FromSeconds(5)))
            {
                if (!ipl.IsAcquired)
                {
                    App.Logger.WriteLine(LOG_IDENT, "Failed to update! (Could not obtain singleton mutex)");
                    return;
                }

                // prior to 2.8.0, auto-updating was handled with this... bruteforce method
                // now it's handled with the system mutex you see above, but we need to keep this logic for <2.8.0 versions
                for (int i = 1; i <= 10; i++)
                {
                    try
                    {
                        if (App.IsFolderBuild)
                            CopyPayloadFolder(Paths.Process);
                        else
                            Filesystem.InstallSingleFile(Paths.Process, Paths.Application);
                        break;
                    }
                    catch (Exception ex)
                    {
                        if (i == 1)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "Waiting for write permissions to update version");
                        }
                        else if (i == 10)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "Could not apply the update after 10 attempts.");
                            App.Logger.WriteException(LOG_IDENT, ex);
                            if (!App.LaunchSettings.QuietFlag.Active)
                                Frontend.ShowMessageBox(Strings.Installer_Install_CannotOverwrite + "\n\n" + ex.Message, MessageBoxImage.Error);
                            return;
                        }

                        Thread.Sleep(500);
                    }
                }
            }

            using (var uninstallKey = Registry.CurrentUser.CreateSubKey(App.UninstallKey))
            {
                uninstallKey.SetValueSafe("DisplayVersion", App.Version);

                uninstallKey.SetValueSafe("Publisher", App.ProjectOwner);
                uninstallKey.SetValueSafe("HelpLink", App.ProjectHelpLink);
                uninstallKey.SetValueSafe("URLInfoAbout", App.ProjectSupportLink);
                uninstallKey.SetValueSafe("URLUpdateInfo", App.ProjectDownloadLink);
            }

            // update migrations

            if (existingVer is not null)
            {
                if (Utilities.CompareVersions(existingVer, "2.2.0") == VersionComparison.LessThan)
                {
                    string path = Path.Combine(Paths.Integrations, "rbxfpsunlocker");

                    try
                    {
                        if (Directory.Exists(path))
                            Directory.Delete(path, true);
                    }
                    catch (Exception ex)
                    {
                        App.Logger.WriteException(LOG_IDENT, ex);
                    }
                }

                if (Utilities.CompareVersions(existingVer, "2.3.0") == VersionComparison.LessThan)
                {
                    string injectorLocation = Path.Combine(Paths.Modifications, "dxgi.dll");
                    string configLocation = Path.Combine(Paths.Modifications, "ReShade.ini");

                    if (File.Exists(injectorLocation))
                        File.Delete(injectorLocation);

                    if (File.Exists(configLocation))
                        File.Delete(configLocation);
                }


                if (Utilities.CompareVersions(existingVer, "2.5.0") == VersionComparison.LessThan)
                {
                    App.FastFlags.SetValue("DFFlagDisableDPIScale", null);
                    App.FastFlags.SetValue("DFFlagVariableDPIScale2", null);
                }

                if (Utilities.CompareVersions(existingVer, "2.6.0") == VersionComparison.LessThan)
                {
                    if (App.Settings.Prop.UseDisableAppPatch)
                    {
                        try
                        {
                            File.Delete(Path.Combine(Paths.Modifications, "ExtraContent\\places\\Mobile.rbxl"));
                        }
                        catch (Exception ex)
                        {
                            App.Logger.WriteException(LOG_IDENT, ex);
                        }

                        App.Settings.Prop.EnableActivityTracking = true;
                    }

                    if (App.Settings.Prop.BootstrapperStyle == BootstrapperStyle.ClassicFluentDialog)
                        App.Settings.Prop.BootstrapperStyle = BootstrapperStyle.FluentDialog;

                    _ = int.TryParse(App.FastFlags.GetPreset("Rendering.Framerate"), out int x);
                    if (x == 0)
                        App.FastFlags.SetPreset("Rendering.Framerate", null);
                }

                if (Utilities.CompareVersions(existingVer, "2.8.0") == VersionComparison.LessThan)
                {
                    if (isAutoUpgrade)
                    {
                        if (App.LaunchSettings.Args.Length == 0)
                            App.LaunchSettings.RobloxLaunchMode = LaunchMode.Player;

                        string? query = App.LaunchSettings.Args.FirstOrDefault(x => x.Contains("roblox"));

                        if (query is not null)
                        {
                            App.LaunchSettings.RobloxLaunchMode = LaunchMode.Player;
                            App.LaunchSettings.RobloxLaunchArgs = query;
                        }
                    }

                    string oldDesktopPath = Path.Combine(Paths.Desktop, "Play Roblox.lnk");

                    // 清掉旧版留在 Programs\<名字>\ 下的开始菜单目录
                    foreach (string legacyName in new[] { "Bloxstrap", "Bloxstrap Pro" })
                    {
                        string legacyPath = Path.Combine(Paths.WindowsStartMenu, legacyName);

                        if (!Directory.Exists(legacyPath))
                            continue;

                        try
                        {
                            Directory.Delete(legacyPath, true);
                        }
                        catch (Exception ex)
                        {
                            App.Logger.WriteException(LOG_IDENT, ex);
                        }

                        Shortcut.Create(Paths.Application, "", StartMenuShortcut);
                    }

                    if (File.Exists(oldDesktopPath))
                        File.Move(oldDesktopPath, DesktopShortcut, true);

                    Registry.CurrentUser.DeleteSubKeyTree("Software\\Bloxstrap", false);

                    WindowsRegistry.RegisterPlayer();

                    App.FastFlags.SetValue("FFlagDisableNewIGMinDUA", null);
                    App.FastFlags.SetValue("FFlagFixGraphicsQuality", null);
                }

                if (Utilities.CompareVersions(existingVer, "2.8.1") == VersionComparison.LessThan)
                {
                    // wipe all escape menu flag presets
                    App.FastFlags.SetValue("FIntNewInGameMenuPercentRollout3", null);
                    App.FastFlags.SetValue("FFlagEnableInGameMenuControls", null);
                    App.FastFlags.SetValue("FFlagEnableInGameMenuModernization", null);
                    App.FastFlags.SetValue("FFlagEnableInGameMenuChrome", null);
                    App.FastFlags.SetValue("FFlagFixReportButtonCutOff", null);
                    App.FastFlags.SetValue("FFlagEnableMenuControlsABTest", null);
                    App.FastFlags.SetValue("FFlagEnableV3MenuABTest3", null);
                    App.FastFlags.SetValue("FFlagEnableInGameMenuChromeABTest3", null);
                    App.FastFlags.SetValue("FFlagEnableInGameMenuChromeABTest4", null);
                }

                if (Utilities.CompareVersions(existingVer, "2.8.2") == VersionComparison.LessThan)
                {
                    string robloxDirectory = Path.Combine(Paths.Base, "Roblox");

                    if (Directory.Exists(robloxDirectory))
                    {
                        try
                        {
                            Directory.Delete(robloxDirectory, true);
                        }
                        catch (Exception ex)
                        {
                            App.Logger.WriteLine(LOG_IDENT, "Failed to delete the Roblox directory");
                            App.Logger.WriteException(LOG_IDENT, ex);
                        }
                    }
                }

                if (Utilities.CompareVersions(existingVer, "2.9.0") == VersionComparison.LessThan)
                {
                    // move from App.State to App.RobloxState
                    if (App.State.Prop.GetDeprecatedPlayer() != null)
                        App.RobloxState.Prop.Player = App.State.Prop.GetDeprecatedPlayer()!;

                    if (App.State.Prop.GetDeprecatedStudio() != null)
                        App.RobloxState.Prop.Studio = App.State.Prop.GetDeprecatedStudio()!;

                    if (App.State.Prop.GetDeprecatedModManifest() != null)
                        App.RobloxState.Prop.ModManifest = App.State.Prop.GetDeprecatedModManifest()!;
                }

                App.Settings.Save();
                App.FastFlags.Save();
                App.State.Save();
                App.RobloxState.Save();
            }

            if (currentVer is null)
                return;

            App.SendStat("installAction", "upgrade");

            if (isAutoUpgrade)
            {
#pragma warning disable CS0162 // Unreachable code detected
                if (OpenReleaseNotes)
                    Utilities.ShellExecute($"{App.ProjectDownloadLink}");
#pragma warning restore CS0162 // Unreachable code detected
            }
            else
            {
                Frontend.ShowMessageBox(
                    string.Format(Strings.InstallChecker_Updated, currentVer),
                    MessageBoxImage.Information,
                    MessageBoxButton.OK
                );
            }
        }
    }
}
