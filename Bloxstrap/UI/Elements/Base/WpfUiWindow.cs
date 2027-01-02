using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Wpf.Ui.Mvvm.Contracts;
using Wpf.Ui.Mvvm.Services;

namespace Bloxstrap.UI.Elements.Base
{
    public abstract class WpfUiWindow : UiWindow
    {
        private static readonly IThemeService ThemeManager = new ThemeService();
        private static readonly DispatcherTimer ThemeClock = new(DispatcherPriority.Background);
        private static Models.Persistable.Settings? _themeSettings;
        private static (Color Color, bool IsDark) _background;

        static WpfUiWindow()
        {
            // 独立性能球没有 WpfUiWindow 实例，也通过 RefreshThemeResources 共享这一个时钟。
            ThemeClock.Tick += (_, _) =>
            {
                var now = DateTime.Now;
                var (theme, _) = ThemeEx.Resolve(App.Settings.Prop, now, ThemeEx.HighContrastTheme);
                if ((theme == Enums.Theme.Dark) != _background.IsDark)
                    ApplyThemeToAllWindows();
                else
                    ScheduleClock(now);
            };
            SystemParameters.StaticPropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SystemParameters.HighContrast))
                    ThemeClock.Dispatcher.InvokeAsync(ApplyThemeToAllWindows);
            };
        }

        private static void ScheduleClock(DateTime now)
        {
            if (!App.Settings.Prop.AutoDayNight || SystemParameters.HighContrast)
            {
                ThemeClock.Stop();
                return;
            }

            // 对齐本机整分钟；睡眠恢复、校时或切换时区后无需等到下一次昼夜边界。
            ThemeClock.Interval = TimeSpan.FromMilliseconds(60000 - now.Second * 1000 - now.Millisecond);
            ThemeClock.Start();
        }

        public WpfUiWindow()
        {
            // 窗口共用应用级资源。只有首次初始化及切换外观时才加载字典。
            if (!ReferenceEquals(_themeSettings, App.Settings.Prop))
                RefreshThemeResources();
            ApplyWindowMaterial();
        }

        /// <summary>
        /// 应用到「当前所有已打开的 WpfUiWindow」（主界面、安装向导、关于窗口、弹窗），
        /// 解决以前换主题只刷当前窗口、别的窗口还是旧配色的问题
        /// </summary>
        public static void ApplyThemeToAllWindows()
        {
            RefreshThemeResources();
            foreach (var window in Application.Current.Windows.OfType<WpfUiWindow>().ToArray())
                window.ApplyWindowMaterial();
        }

        /// <summary>
        /// 拦截 WPF-UI 默认的背景处理（它会强行把 Window.Background 改成 Brushes.Transparent 或还原主题画刷），
        /// 交给我们的 WindowBackdropHelper 统一控制模糊 + 半透明染色层 + 液态玻璃高光边
        /// </summary>
        protected override void OnBackdropTypeChanged(BackgroundType oldValue, BackgroundType newValue)
        {
            if (IsLoaded)
            {
                var (color, isDark) = ResolveCurrentBackgroundColor();
                WindowBackdropHelper.ApplyToWindow(this, App.Settings.Prop.BackdropMode, color, isDark);
            }
        }

        internal static void RefreshThemeResources()
        {
            const int customThemeIndex = 2;
            var settings = App.Settings.Prop;
            var now = DateTime.Now;
            var contrastTheme = ThemeEx.HighContrastTheme;
            bool highContrast = contrastTheme.HasValue;
            var (theme, styleName) = ThemeEx.Resolve(settings, now, contrastTheme);
            bool isDark = theme == Enums.Theme.Dark;
            ScheduleClock(now);

            ThemeManager.SetTheme(isDark ? ThemeType.Dark : ThemeType.Light);
            var resources = Application.Current.Resources;
            var style = LoadStyle(styleName) ?? LoadStyle(theme.ToString()) ?? new ResourceDictionary();
            Color background = highContrast ? SystemColors.WindowColor
                : settings.AutoDayNight ? (isDark ? Gray(16) : Colors.White)
                : style["ApplicationBackgroundBrush"] is SolidColorBrush brush ? brush.Color
                : isDark ? Gray(27) : Gray(243);
            _background = (background, isDark);
            if (highContrast || settings.AutoDayNight)
            {
                var surface = new SolidColorBrush(background);
                surface.Freeze();
                style["ApplicationBackgroundBrush"] = surface;
                style["SolidBackgroundFillColorBaseBrush"] = surface;
            }
            resources.MergedDictionaries[customThemeIndex] = style;

            // 强调色也用于选中的导航文字，白底上采用同色系的深绿。
            Color fallback = isDark ? Color.FromRgb(104, 213, 194) : Color.FromRgb(0, 92, 77);
            Color highlight;
            if (highContrast)
                highlight = SystemColors.HighlightColor;
            else if (ThemeEx.TryParseAccent(settings.AccentColor, out var custom) && custom.A == 255)
                highlight = custom;
            else if (settings.AutoDayNight)
                highlight = fallback;
            else
            {
                ThemeManager.SetSystemAccent();
                highlight = resources["SystemAccentColorPrimary"] is Color system ? system : fallback;
            }
            ThemeManager.SetAccent(highlight);
            SetBrush("SystemAccentColorPrimaryBrush", highlight);
            SetBrush("TextOnAccentFillColorPrimaryBrush", highContrast ? SystemColors.HighlightTextColor
                : ThemeEx.UseBlackText(highlight) ? Colors.Black : Colors.White);
            SetBrush("LsText1", highContrast ? SystemColors.WindowTextColor : Gray(isDark ? 245 : 24));
            SetBrush("LsText2", highContrast ? SystemColors.WindowTextColor : Gray(isDark ? 216 : 53));
            SetBrush("LsText3", highContrast ? SystemColors.WindowTextColor : Gray(isDark ? 195 : 76));
            SetBrush("LsCardBorder", highContrast ? SystemColors.WindowTextColor : isDark ? Gray(255, 34) : Gray(0, 42));
            SetBrush("LsDivider", highContrast ? SystemColors.WindowTextColor : isDark ? Gray(255, 29) : Gray(0, 36));
            SetBrush("LsOkFg", highContrast ? SystemColors.WindowTextColor : isDark ? Color.FromRgb(94, 214, 155) : Color.FromRgb(15, 98, 64));
            ApplyGlassBrushes(isDark, highlight);
            _themeSettings = settings;
        }

        private static Color Gray(int value, byte alpha = 255) => Color.FromArgb(alpha, (byte)value, (byte)value, (byte)value);

        private static void SetBrush(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }

        public void ApplyTheme() => ApplyThemeToAllWindows();

        private void ApplyWindowMaterial()
        {
            var (bgColor, isDark) = ResolveCurrentBackgroundColor();
            Enums.BackdropMode mode = App.Settings.Prop.BackdropMode;

            // 设属性触发我们自己的 OnBackdropTypeChanged（若尚未 Loaded 则由 Loaded 事件兜底）
            WindowBackdropType = BackgroundType.Disable;

            Loaded -= OnWindowLoadedApplyBackdrop;
            Loaded += OnWindowLoadedApplyBackdrop;

            if (IsLoaded)
            {
                WindowBackdropHelper.ApplyToWindow(this, mode, bgColor, isDark);
            }

#if QA_BUILD
            BorderBrush = System.Windows.Media.Brushes.Red;
            BorderThickness = new Thickness(4);
#endif
        }

        private static void ApplyGlassBrushes(bool dark, Color accent)
        {
            bool highContrast = SystemParameters.HighContrast;
            bool solid = App.Settings.Prop.BackdropMode == Enums.BackdropMode.Solid;
            byte alpha = (byte)Math.Round(Math.Clamp(App.Settings.Prop.GlassCardPercent, 0, 100) * 2.55);
            SetBrush("LsCardBg", highContrast ? SystemColors.WindowColor : solid ? Gray(dark ? 32 : 246) : Gray(dark ? 54 : 219, alpha));
            SetBrush("LsInsetBg", highContrast ? SystemColors.WindowColor : Gray(dark ? 12 : 225, solid ? (byte)255 : (byte)100));
            SetBrush("LsRailBg", highContrast ? SystemColors.WindowColor : Gray(dark ? 22 : 238, solid ? (byte)255 : (byte)85));
            SetBrush("LsDrawerBg", highContrast ? SystemColors.WindowColor : Gray(dark ? 24 : 249));
            Application.Current.Resources["LsPreviewTint"] = highContrast ? SystemColors.WindowColor
                : WindowBackdropHelper.TintColor(App.Settings.Prop.BackdropMode, _background.Color, accent);
        }

        public static void RefreshGlassLayers()
        {
            var (bg,dark) = ResolveCurrentBackgroundColor();
            var accent = ((SolidColorBrush)Application.Current.Resources["SystemAccentColorPrimaryBrush"]).Color;
            ApplyGlassBrushes(dark,accent);
            foreach (var window in Application.Current.Windows.OfType<WpfUiWindow>())
                if (window.IsLoaded) WindowBackdropHelper.AttachOrUpdateLayers(window,
                    SystemParameters.HighContrast ? Enums.BackdropMode.Solid : App.Settings.Prop.BackdropMode, bg, dark);
        }

        private static (Color Color, bool IsDark) ResolveCurrentBackgroundColor() => _background;

        private void OnWindowLoadedApplyBackdrop(object sender, RoutedEventArgs e)
        {
            var (bgColor, isDark) = ResolveCurrentBackgroundColor();
            WindowBackdropHelper.ApplyToWindow(this, App.Settings.Prop.BackdropMode, bgColor, isDark);
        }

        /// <summary>配置文件里的名字对不上时返回 null，交给调用方回退</summary>
        private static ResourceDictionary? LoadStyle(string name)
        {
            try
            {
                return new ResourceDictionary { Source = new Uri($"pack://application:,,,/UI/Style/{name}.xaml") };
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("WpfUiWindow::LoadStyle", $"{name}.xaml 加载失败：{ex.Message}");
                return null;
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            if (App.Settings.Prop.WPFSoftwareRender || App.LaunchSettings.NoGPUFlag.Active)
            {
                if (PresentationSource.FromVisual(this) is HwndSource hwndSource)
                    hwndSource.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
            }

            base.OnSourceInitialized(e);
        }
    }
}
