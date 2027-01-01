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
            Unloaded += (_, _) => ++_recentGeneration;
            Loaded += (_, _) =>
            {
                RefreshHomeState();
                _ = LoadRecentAsync();
            };
        }

        private void RefreshHomeState()
        {
            // 1. 当前方案概要：匹配内置 6 套预设之一的 flag 集合，匹配不到显示「自定义」
            var builtin = FastFlagProfileDefaults.GetBuiltinProfiles();
            var current = App.FastFlags.Prop;
            string matchedName = Strings.Perf_CustomCurrent;
            string matchedDesc = Strings.Perf_CustomCurrentDesc;

            foreach (var p in builtin.OrderByDescending(profile => profile.Flags.Count))
            {
                if (IsSubsetMatch(p.Flags, current))
                {
                    matchedName = p.Name;
                    matchedDesc = FastFlagProfileDefaults.GetProfileNote(matchedName);
                    break;
                }
            }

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

            ActiveProfileLabel.Text = String.Format(Strings.Home_CurrentProfileFormat, matchedName);
            ActiveProfileName.Text = matchedName;
            ActiveProfileDesc.Text = matchedDesc;

            FpsValue.Text = fps;
            QualityValue.Text = quality;
            LaunchSub.Text = matchedName + " · " + fps;

            ConfigDesc.Text = matchedName + " · " + fps;

            // 3. 官方白名单状态
            var allowlist = global::Bloxstrap.Utility.RobloxFastFlagAllowlist.Current;
            int allowed = current.Keys.Count(key => global::Bloxstrap.Utility.RobloxFastFlagAllowlist.IsAllowed(key, allowlist));
            int blocked = current.Count - allowed;
            bool allowlistKnown = allowlist is not null && allowlist.Count > 0;

            string allowText = !allowlistKnown ? Strings.Perf_Unknown
                : blocked == 0 ? Strings.Perf_Allowed
                : Strings.Perf_Blocked + " (" + blocked + ")";

            AllowlistPill.Text = allowText;
            AllowlistValue.Text = allowText;
            FlagSummary.Text = !allowlistKnown
                ? $"{Strings.Perf_Allowlist}: {Strings.Perf_Unknown}"
                : $"{Strings.Perf_Allowed}: {allowed}    {Strings.Perf_Blocked}: {blocked}";

            ConfigBadge.Text = App.FastFlags.Changed ? Strings.Menu_UnsavedIndicator : Strings.Home_ConfigWritten;
            ChannelPill.Text = fps;
        }

        private static bool IsSubsetMatch(Dictionary<string, string> preset, Dictionary<string, object> current)
        {
            foreach (var kv in preset)
            {
                string? cur = current.TryGetValue(kv.Key, out object? v) ? v?.ToString() : null;
                if (!String.Equals(cur, kv.Value, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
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

        private void PreviewOverlay_Click(object sender, RoutedEventArgs e)
            => global::Bloxstrap.UI.Elements.Dialogs.ServerOverlayWindow.ShowPreview(Window.GetWindow(this));

        private void OpenLibrary_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("games");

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
