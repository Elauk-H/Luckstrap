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
            ApplyTheme();
        }

        /// <summary>
        /// 应用到「当前所有已打开的 WpfUiWindow」（主界面、安装向导、关于窗口、弹窗），
        /// 解决以前换主题只刷当前窗口、别的窗口还是旧配色的问题
        /// </summary>
        public static void ApplyThemeToAllWindows()
        {
            foreach (Window window in System.Windows.Application.Current.Windows)
            {
                if (window is WpfUiWindow themed)
                    themed.ApplyTheme();
            }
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

        public void ApplyTheme()
        {
            const int customThemeIndex = 2; // index for CustomTheme merged dictionary

            bool isDark = App.Settings.Prop.Theme.GetFinal() == Enums.Theme.Dark;

            _themeService.SetTheme(isDark ? ThemeType.Dark : ThemeType.Light);
            _themeService.SetSystemAccent();

            // 预设主题自带强调色，覆盖系统那份。空着就保持系统色
            if (ThemeEx.TryParseAccent(App.Settings.Prop.AccentColor, out Color accent))
                _themeService.SetAccent(accent);

            string baseStyle = isDark ? "Dark" : "Light";
            string styleName = String.IsNullOrEmpty(App.Settings.Prop.ThemeStyle) ? baseStyle : App.Settings.Prop.ThemeStyle;

            var styleDict = LoadStyle(styleName) ?? LoadStyle(baseStyle) ?? new ResourceDictionary();
            Application.Current.Resources.MergedDictionaries[customThemeIndex] = styleDict;

            var (bgColor, _) = ResolveCurrentBackgroundColor();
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

        private static (Color Color, bool IsDark) ResolveCurrentBackgroundColor()
        {
            bool isDark = App.Settings.Prop.Theme.GetFinal() == Enums.Theme.Dark;
            string baseStyle = isDark ? "Dark" : "Light";
            string styleName = String.IsNullOrEmpty(App.Settings.Prop.ThemeStyle) ? baseStyle : App.Settings.Prop.ThemeStyle;
            var dict = LoadStyle(styleName) ?? LoadStyle(baseStyle);

            Color bgColor = isDark ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Color.FromRgb(0xF3, 0xF3, 0xF3);
            if (dict is not null && dict["ApplicationBackgroundBrush"] is SolidColorBrush scb)
                bgColor = scb.Color;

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
