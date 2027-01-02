using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Wpf.Ui.Mvvm.Contracts;
using Wpf.Ui.Mvvm.Services;

namespace Bloxstrap.UI.Elements.Base
{
    public abstract class WpfUiWindow : UiWindow
    {
        private readonly IThemeService _themeService = new ThemeService();

        public WpfUiWindow()
        {
            // Tool windows share the toolbar's palette. Do not reload all application
            // dictionaries every time another widget becomes visible.
            if (this is Dialogs.OverlayWidgetWindow && Application.Current.Windows.OfType<Dialogs.GameOverlayWindow>().Any())
                ApplyWindowMaterial();
            else
                ApplyTheme();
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

        internal static void RefreshThemeResources() => ApplyThemeResources(new ThemeService());

        private static void ApplyThemeResources(IThemeService themeService)
        {
            const int customThemeIndex = 2; // index for CustomTheme merged dictionary

            bool isDark = App.Settings.Prop.Theme.GetFinal() == Enums.Theme.Dark;

            themeService.SetTheme(isDark ? ThemeType.Dark : ThemeType.Light);
            themeService.SetSystemAccent();

            // 预设主题自带强调色，覆盖系统那份。空着就保持系统色
            if (ThemeEx.TryParseAccent(App.Settings.Prop.AccentColor, out Color accent))
                themeService.SetAccent(accent);

            string baseStyle = isDark ? "Dark" : "Light";
            string styleName = String.IsNullOrEmpty(App.Settings.Prop.ThemeStyle) ? baseStyle : App.Settings.Prop.ThemeStyle;

            var styleDict = LoadStyle(styleName) ?? LoadStyle(baseStyle) ?? new ResourceDictionary();
            Application.Current.Resources.MergedDictionaries[customThemeIndex] = styleDict;
            var resources = Application.Current.Resources;
            Color highlight = ThemeEx.TryParseAccent(App.Settings.Prop.AccentColor, out var custom) && custom.A == 255
                ? custom : resources["SystemAccentColorPrimary"] is Color system ? system : Color.FromRgb(104,213,194);
            void SetBrush(string key, Color color)
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                resources[key] = brush;
            }
            static double Linear(byte channel)
            {
                double c = channel / 255d;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            double light = .2126 * Linear(highlight.R) + .7152 * Linear(highlight.G) + .0722 * Linear(highlight.B);
            SetBrush("SystemAccentColorPrimaryBrush",highlight);
            SetBrush("TextOnAccentFillColorPrimaryBrush",light > .179 ? Colors.Black : Colors.White);
            SetBrush("LsText1",isDark ? Color.FromRgb(241,245,247) : Color.FromRgb(24,33,39));
            SetBrush("LsText2",isDark ? Color.FromRgb(206,215,222) : Color.FromRgb(48,63,75));
            SetBrush("LsText3",isDark ? Color.FromRgb(182,196,205) : Color.FromRgb(65,80,91));
            ApplyGlassBrushes(isDark,highlight);
            SetBrush("LsCardBorder",isDark ? Color.FromArgb(34,255,255,255) : Color.FromArgb(42,31,46,60));
            SetBrush("LsDivider",isDark ? Color.FromArgb(29,255,255,255) : Color.FromArgb(36,31,46,60));
            SetBrush("LsOkFg",isDark ? Color.FromRgb(94,214,155) : Color.FromRgb(15,98,64));

        }

        public void ApplyTheme()
        {
            ApplyThemeResources(_themeService);
            ApplyWindowMaterial();
        }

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
            var res = Application.Current.Resources;
            bool solid = App.Settings.Prop.BackdropMode == Enums.BackdropMode.Solid;
            byte alpha = (byte)Math.Round(Math.Clamp(App.Settings.Prop.GlassCardPercent,0,100) * 2.55);
            void Set(string key, Color c)
            {
                var brush = new SolidColorBrush(c);
                brush.Freeze();
                res[key] = brush;
            }
            Set("LsCardBg",solid ? (dark ? Color.FromRgb(32,38,46) : Color.FromRgb(222,228,233)) :
                dark ? Color.FromArgb(alpha,57,63,70) : Color.FromArgb(alpha,203,214,224));
            Set("LsInsetBg",dark ? Color.FromArgb(solid ? (byte)255 : (byte)85,14,20,26) : Color.FromArgb(solid ? (byte)255 : (byte)110,200,211,221));
            Set("LsRailBg",dark ? Color.FromArgb(solid ? (byte)255 : (byte)65,19,25,31) : Color.FromArgb(solid ? (byte)255 : (byte)100,205,215,225));
            Set("LsDrawerBg", dark ? Color.FromRgb(25,32,39) : Color.FromRgb(230,236,241));
            res["LsPreviewTint"] = WindowBackdropHelper.TintColor(App.Settings.Prop.BackdropMode, dark ? Color.FromRgb(23,27,33) : Color.FromRgb(216,224,231), accent);
        }

        public static void RefreshGlassLayers()
        {
            var (bg,dark) = ResolveCurrentBackgroundColor();
            var accent = ((SolidColorBrush)Application.Current.Resources["SystemAccentColorPrimaryBrush"]).Color;
            ApplyGlassBrushes(dark,accent);
            foreach (var window in Application.Current.Windows.OfType<WpfUiWindow>())
                if (window.IsLoaded) WindowBackdropHelper.AttachOrUpdateLayers(window, App.Settings.Prop.BackdropMode, bg, dark);
        }

        private static (Color Color, bool IsDark) ResolveCurrentBackgroundColor()
        {
            bool isDark = App.Settings.Prop.Theme.GetFinal() == Enums.Theme.Dark;
            string baseStyle = isDark ? "Dark" : "Light";
            string styleName = String.IsNullOrEmpty(App.Settings.Prop.ThemeStyle) ? baseStyle : App.Settings.Prop.ThemeStyle;
            var dict = LoadStyle(styleName) ?? LoadStyle(baseStyle);

            Color bgColor = isDark ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Color.FromRgb(0xF3, 0xF3, 0xF3);
            if (dict is not null && dict["ApplicationBackgroundBrush"] is SolidColorBrush scb)
                bgColor = scb.Color;

            if (!isDark)
                bgColor = Color.FromRgb((byte)Math.Min(226,(int)bgColor.R), (byte)Math.Min(230,(int)bgColor.G), (byte)Math.Min(234,(int)bgColor.B));
            return (bgColor, isDark);
        }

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
