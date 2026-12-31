using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

using Bloxstrap.Models;
using Bloxstrap.UI.ViewModels.Settings;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 启动器新首页：主操作「立即启动 Roblox」、当前性能方案、主题与玻璃材质速切、四个常用快捷入口
    /// </summary>
    public partial class HomePage
    {
        public class HomeBackdropItem
        {
            public BackdropMode Mode { get; set; }
            public string Label { get; set; } = "";
            public override string ToString() => Label;
        }

        public class HomeAppearanceContext
        {
            public List<string> BackdropModes => new()
            {
                Strings.Backdrop_LiquidGlass,
                Strings.Backdrop_Mica,
                Strings.Backdrop_Acrylic,
                Strings.Backdrop_Solid
            };

            public string SelectedBackdrop
            {
                get => App.Settings.Prop.BackdropMode switch
                {
                    BackdropMode.Mica => Strings.Backdrop_Mica,
                    BackdropMode.Acrylic => Strings.Backdrop_Acrylic,
                    BackdropMode.Solid => Strings.Backdrop_Solid,
                    _ => Strings.Backdrop_LiquidGlass
                };
                set
                {
                    App.Settings.Prop.BackdropMode = value switch
                    {
                        var v when v == Strings.Backdrop_Mica => BackdropMode.Mica,
                        var v when v == Strings.Backdrop_Acrylic => BackdropMode.Acrylic,
                        var v when v == Strings.Backdrop_Solid => BackdropMode.Solid,
                        _ => BackdropMode.LiquidGlass
                    };
                    App.Settings.Save();
                    Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
                }
            }
        }

        public HomePage()
        {
            InitializeComponent();
            DataContext = new HomeAppearanceContext();
            Loaded += (_, _) => RefreshHomeState();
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

            var allowlist = global::Bloxstrap.Utility.RobloxFastFlagAllowlist.Current;
            int allowed = current.Keys.Count(key => global::Bloxstrap.Utility.RobloxFastFlagAllowlist.IsAllowed(key, allowlist));
            FlagSummary.Text = allowlist is null || allowlist.Count == 0
                ? $"{Strings.Perf_Allowlist}: {Strings.Perf_Unknown}"
                : $"{Strings.Perf_Allowed}: {allowed}    {Strings.Perf_Blocked}: {current.Count - allowed}";

            ActiveProfileName.Text = matchedName;
            ActiveProfileDesc.Text = matchedDesc;

            // 2. 主题色板：展示最常用的 6 套彩色主题色圆，点击即换整套主题（配色 + 强调色）
            HomeThemeSwatches.Children.Clear();
            string[] styles = { "Forest", "DeepBlue", "Violet", "Amber", "Glacier", "Rose" };
            string[] accents = { "#22C55E", "#3B82F6", "#A855F7", "#F97316", "#22D3EE", "#F43F5E" };

            for (int i = 0; i < styles.Length; i++)
            {
                string style = styles[i];
                string accent = accents[i];

                var ring = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = (Brush)new BrushConverter().ConvertFromString(accent)!,
                    BorderThickness = App.Settings.Prop.ThemeStyle == style ? new Thickness(2.5) : new Thickness(0),
                    BorderBrush = new SolidColorBrush(Colors.White),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = (StyleName: style, Accent: accent),
                    ToolTip = style
                };
                ring.MouseLeftButtonUp += ThemeSwatch_Click;
                HomeThemeSwatches.Children.Add(ring);
            }

            // 刷新下拉选中态而不触发 setter 无限循环
            HomeBackdropCombo.ItemsSource = new[] { Strings.Backdrop_LiquidGlass, Strings.Backdrop_Mica, Strings.Backdrop_Acrylic, Strings.Backdrop_Solid };
            HomeBackdropCombo.Text = ((HomeAppearanceContext)DataContext).SelectedBackdrop;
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

        private void ThemeSwatch_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is not Border { Tag: ValueTuple<string, string> info })
                return;

            App.Settings.Prop.Theme = Enums.Theme.Dark;
            App.Settings.Prop.ThemeStyle = info.Item1;
            App.Settings.Prop.AccentColor = info.Item2;
            App.Settings.Save();
            Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();

            if (Window.GetWindow(this) is MainWindow mw)
                mw.MarkAllSaved();

            RefreshHomeState();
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

        private void OpenLibrary_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("games");

        private void OpenPerformance_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("performance");

        private void OpenCustomProfiles_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("ffprofiles");

        private void OpenWorkshopLink_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.NavigateToTag("workshop");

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
