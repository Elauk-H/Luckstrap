using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using Bloxstrap.Integrations;
using Bloxstrap.Models.Entities;

using Bloxstrap.Models;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 启动器首页（控制台）：问候 + 当前方案卡（含启动按钮）+ 参数配置卡 + 底部提示条
    /// </summary>
    public partial class HomePage
    {
        public HomePage()
        {
            InitializeComponent();
            PreviewGameOverlay.Content = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "悬浮工具条" : "Game toolbar";
            StudioPage.ObserveInstallation(this, RefreshStudio);
            Unloaded += (_, _) => ++_recentGeneration;
            Loaded += (_, _) =>
            {
                RefreshHomeState();
                InitializeAppearance();
                _ = RefreshAllowlistAsync();
                _ = LoadRecentAsync();
            };
        }

        private void RefreshStudio(StudioInstallation? installation)
        {
            bool installed = installation is not null;
            bool zhStudio = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
            StudioActionLabel.Text = installed ? (zhStudio ? "启动 Studio" : "Launch Studio") : (zhStudio ? "安装 Studio" : "Install Studio");
            LaunchStudioButton.ToolTip = installed ? Strings.LaunchMenu_LaunchRobloxStudio : Strings.Studio_Help;
            System.Windows.Automation.AutomationProperties.SetName(LaunchStudioButton, installed ? Strings.LaunchMenu_LaunchRobloxStudio : StudioActionLabel.Text);
        }

        internal void RefreshHomeState()
        {
            var current = App.FastFlags.Prop;
            var matched = FastFlagProfileDefaults.MatchBuiltin(current);
            string matchedName = matched?.Name ?? Strings.Perf_CustomCurrent;
            string matchedDesc = matched is null ? Strings.Perf_CustomCurrentDesc : FastFlagProfileDefaults.GetProfileNote(matched.Name);

            // 2. 关键指标：帧率上限与画质档位，取当前实际写入的 flag，没有就显示默认
            string fps = current.TryGetValue("DFIntTaskSchedulerTargetFps", out object? fpsObj) && fpsObj?.ToString() is { Length: > 0 } fpsText
                ? fpsText + " FPS"
                : Strings.Perf_Tags_FPS_Default;
            string quality = current.TryGetValue("DFIntTextureQualityOverride", out object? texObj) && texObj?.ToString() is { Length: > 0 } texText
                ? texText
                : Strings.Home_QualityDefault;

            string greeting = Strings.Home_Greeting;
            string? accountHandle = null;
            try
            {
                string? blob = global::Bloxstrap.Utility.RobloxCookies.ReadBlob();
                var account = global::Bloxstrap.Integrations.CurrentAccount.ReadSaved(blob)
                    ?? global::Bloxstrap.Integrations.CurrentAccount.ReadLocal();
                if (account is not null && account.Title.Length > 0)
                {
                    bool zh = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                    greeting += (zh ? "，" : ", ") + account.Title;
                }
                if (account is not null && account.Name.Length > 0)
                    accountHandle = "@" + account.Name;
            }
            catch
            {
                // 读不到本地登录态就保持默认问候语
            }

            GreetingText.Text = greeting;
            string readyText = String.Format(Strings.Home_ReadySubtitle, matchedName);
            HomeSubtitle.Text = accountHandle is null ? readyText : accountHandle + " · " + readyText;

            ActiveProfileLabel.Text = Strings.Home_CurrentProfile;
            ActiveProfileName.Text = matchedName;
            ActiveProfileDesc.Text = matchedDesc;

            FpsValue.Text = fps;
            bool overrideOn = current.TryGetValue("DFFlagTextureQualityOverrideEnabled", out var flag) &&
                Boolean.TryParse(flag?.ToString(), out bool enabled) && enabled;
            QualityValue.Text = overrideOn && Int32.TryParse(quality, out int level) && level >= 0
                ? String.Format(Strings.Shell_QualityLevel, level) : Strings.Home_QualityDefault;
            LaunchSub.Text = matchedName + " · " + fps;

            ConfigDesc.Text = matchedName + " · " + fps;

            ChannelPill.Text = App.Settings.Prop.BackdropMode switch
            {
                BackdropMode.Mica => Strings.Backdrop_Mica,
                BackdropMode.Solid => Strings.Backdrop_Solid,
                BackdropMode.Acrylic => Strings.Backdrop_Acrylic,
                _ => Strings.Backdrop_LiquidGlass
            };
            bool associated = false;
            try
            {
                using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"roblox-player\shell\open\command");
                associated = key?.GetValue("") is string cmd && cmd.TrimStart().StartsWith($"\"{Paths.Application}\" ", StringComparison.OrdinalIgnoreCase) && File.Exists(Paths.Application);
            }
            catch (UnauthorizedAccessException) { }
            ProtocolStatus.Text = !App.Settings.Prop.InterceptBrowserLaunches ? Strings.Shell_ProtocolOff : associated ? Strings.Shell_ProtocolOK : Strings.Shell_ProtocolCheck;
            ProtocolDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, associated && App.Settings.Prop.InterceptBrowserLaunches ? "LsOkFg" : "LsText3");
            FlagSummary.Text = String.Format(Strings.Shell_ParamTotal,current.Count);
            ConfigBadge.Text = !App.Settings.Prop.UseFastFlagManager ? Strings.Shell_ManagerOff : App.FastFlags.Changed ? Strings.Menu_UnsavedIndicator
                : File.Exists(App.FastFlags.FileLocation) ? Strings.Shell_ConfigPresent : Strings.Shell_NoConfig;
        }

        private async Task RefreshAllowlistAsync()
        {
            AllowlistValue.Text = Strings.Shell_Checking;
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var (live, _) = await RobloxFastFlagAllowlist.RefreshAsync(App.HttpClient,Path.Combine(Paths.Base,"Cache","FastFlagAllowlist.json"),ct:budget.Token);
            if (!IsLoaded) return;
            var list = RobloxFastFlagAllowlist.Current;
            if (list is null || list.Count == 0) { AllowlistValue.Text = Strings.Shell_NotVerified; return; }
            var keys = App.FastFlags.Prop.Keys;
            int blocked = keys.Count(k => !RobloxFastFlagAllowlist.IsAllowed(k,list));
            AllowlistValue.Text = (blocked == 0 ? Strings.Perf_Allowed : String.Format(Strings.Shell_NotListed,blocked)) + (live ? "" : Strings.Shell_Cached);
        }

        private bool _syncAppearance;
        private void InitializeAppearance()
        {
            _syncAppearance = true;
            HomeBackdropCombo.ItemsSource = new Dictionary<BackdropMode,string>
            {
                [BackdropMode.LiquidGlass] = Strings.Backdrop_LiquidGlass, [BackdropMode.Mica] = Strings.Backdrop_Mica,
                [BackdropMode.Acrylic] = Strings.Backdrop_Acrylic, [BackdropMode.Solid] = Strings.Backdrop_Solid
            };
            HomeBackdropCombo.SelectedValue = App.Settings.Prop.BackdropMode;
            HomeThemeSwatches.Children.Clear();
            var appearance = new global::Bloxstrap.UI.ViewModels.Settings.AppearanceViewModel(this);
            foreach (var theme in appearance.Themes)
            {
                var swatch = new Button { Width = 24, Height = 26, Padding = new Thickness(2), Style = (Style)FindResource("LsGhostButton"), ToolTip = theme.Name,
                    Content = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Fill = theme.PreviewAccent } };
                System.Windows.Automation.AutomationProperties.SetName(swatch,theme.Name);
                swatch.Click += (_, _) =>
                {
                    appearance.SelectedTheme = theme;
                    App.Settings.Save();
                    (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
                };
                HomeThemeSwatches.Children.Add(swatch);
            }
            _syncAppearance = false;
        }

        private void HomeBackdropChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncAppearance || HomeBackdropCombo.SelectedValue is not BackdropMode mode) return;
            App.Settings.Prop.BackdropMode = mode;
            ChannelPill.Text = HomeBackdropCombo.Text;
            if (HomeBackdropCombo.SelectedItem is KeyValuePair<BackdropMode,string> item) ChannelPill.Text = item.Value;
            App.Settings.Save();
            (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
            global::Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
        }

        private void OpenCustomProfiles_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("ffprofiles");
        private void OpenWorkshopLink_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("workshop");

        private void LaunchStudio_Click(object sender, RoutedEventArgs e)
        {
            // Never silently install Studio from the home page. Show the installation action first.
            var installation = StudioInstallation.Find();
            RefreshStudio(installation);
            if (installation is null)
            {
                (Window.GetWindow(this) as MainWindow)?.ShowHub("games", 4);
                return;
            }
            try { StudioPage.StartStudio(installation); }
            catch (Exception ex)
            {
                App.Logger.WriteException("HomePage::Studio", ex);
                Frontend.ShowMessageBox($"{Strings.Studio_LaunchFailed}\n{ex.Message}", MessageBoxImage.Error);
            }
        }

        private void LaunchRoblox_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 新开一个独立进程走 -player 引导流程，自带更新检查和进度窗，
                // 关掉主界面也不影响游戏启动
                Process.Start(new ProcessStartInfo
                {
                    FileName = Paths.Process,
                    Arguments = "-player",
                    UseShellExecute = false
                });
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("HomePage::LaunchRoblox", ex.ToString());
                Frontend.ShowMessageBox(ex.Message, System.Windows.MessageBoxImage.Error);
            }
        }

        private int _recentGeneration;
        private async Task LoadRecentAsync()
        {
            int generation = ++_recentGeneration;
            try
            {
                var history = await Task.Run(() => ServerHistoryStore.Load());
                if (!IsLoaded || generation != _recentGeneration) return;
                void Draw()
                {
                    RecentList.ItemsSource = RecentGames.SelectLatest(history).Select(game =>
                    {
                        var details = game.UniverseDetails ?? (game.UniverseId > 0 ? UniverseDetails.LoadFromCache(game.UniverseId) : null);
                        var name = details?.Data?.Name;
                        var url = details?.Thumbnail?.ImageUrl;
                        return new { game.PlaceId, Name = String.IsNullOrWhiteSpace(name) ? $"Roblox {game.PlaceId}" : name,
                            Initial = String.IsNullOrWhiteSpace(name) ? "R" : System.Globalization.StringInfo.GetNextTextElement(name),
                            ThumbnailUrl = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null };
                    }).ToArray();
                    RecentEmptyText.Visibility = RecentList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                Draw();
                if (history.Any(x => x.PlaceId > 0 && x.UniverseId == 0))
                {
                    await RobloxPlaceResolver.ResolveAsync(history);
                    if (!IsLoaded || generation != _recentGeneration) return;
                    Draw();
                }
                var missing = RecentGames.SelectLatest(history).Select(x => x.UniverseId)
                    .Where(id => id > 0 && UniverseDetails.LoadFromCache(id) is null).ToArray();
                if (missing.Length == 0) return;
                await UniverseDetails.FetchBulk(String.Join(",", missing));
                if (IsLoaded && generation == _recentGeneration) Draw();
            }
            catch (Exception ex)
            {
                if (IsLoaded && generation == _recentGeneration && RecentList.Items.Count == 0)
                    RecentEmptyText.Visibility = Visibility.Visible;
                App.Logger.WriteLine("HomePage::Recent", ex.GetType().Name);
            }
        }

        private void RecentGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: long place } || place <= 0) return;
            try
            {
                var start = new ProcessStartInfo(Paths.Process) { UseShellExecute = false };
                start.ArgumentList.Add($"roblox://experiences/start?placeId={place}");
                Process.Start(start);
            }
            catch (Exception ex) { Frontend.ShowMessageBox(ex.Message, MessageBoxImage.Error); }
        }

        private void PreviewGameOverlay_Click(object sender, RoutedEventArgs e)
            => global::Bloxstrap.UI.Elements.Dialogs.GameOverlayWindow.ShowPreview(Window.GetWindow(this));

        private void PreviewOverlay_Click(object sender, RoutedEventArgs e)
            => global::Bloxstrap.UI.Elements.Dialogs.ServerOverlayWindow.ShowPreview(Window.GetWindow(this));

        private void OpenLibrary_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.ShowHub("games", 0);

        private void OpenPerformance_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("performance");

        private void OpenNetworkTest_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("nettest");

        private void NavigateSidePage_Click(object sender, RoutedEventArgs e)
        {
            string? tag = sender switch
            {
                FrameworkElement fe when fe.Tag is string s => s,
                System.Windows.Controls.Primitives.ButtonBase button when button.CommandParameter is string value => value,
                _ => null
            };

            if (tag == "perf")
                tag = "performance";

            if (!String.IsNullOrEmpty(tag))
                (Window.GetWindow(this) as MainWindow)?.NavigateToTag(tag);
        }
    }
}
