using System.Windows.Media;

using Microsoft.Win32;

namespace Bloxstrap.Extensions
{
    public static class ThemeEx
    {
        internal static Theme? HighContrastTheme => System.Windows.SystemParameters.HighContrast
            ? (UseBlackText(System.Windows.SystemColors.WindowColor) ? Theme.Light : Theme.Dark)
            : null;

        public static Theme GetFinal(this Theme dialogTheme) =>
            ResolveTheme(dialogTheme, App.Settings.Prop.AutoDayNight, DateTime.Now, HighContrastTheme);

        internal static Theme ResolveTemplate(Theme template, Settings settings, DateTime localTime, Theme? highContrast) =>
            highContrast ?? (template == Theme.Default ? Resolve(settings, localTime, null).Theme : template);

        internal static (Theme Theme, string Style) Resolve(Settings settings, DateTime localTime, Theme? highContrast)
        {
            var theme = ResolveTheme(settings.Theme, settings.AutoDayNight, localTime, highContrast);
            string style = highContrast.HasValue || settings.AutoDayNight || string.IsNullOrEmpty(settings.ThemeStyle)
                ? theme.ToString() : settings.ThemeStyle;
            return (theme, style);
        }

        private static Theme ResolveTheme(Theme dialogTheme, bool automatic, DateTime localTime, Theme? highContrast)
        {
            if (highContrast.HasValue)
                return highContrast.Value;

            if (automatic)
                return localTime.Hour is >= 7 and < 19 ? Theme.Light : Theme.Dark;

            if (dialogTheme != Theme.Default)
                return dialogTheme;

            using var key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");

            if (key?.GetValue("AppsUseLightTheme") is int value && value == 0)
                return Theme.Dark;

            return Theme.Light;
        }

        // 黑白文字取对比度更高的一种，避免浅色按钮上的白字。
        internal static bool UseBlackText(Color color)
        {
            static double Linear(byte channel)
            {
                double c = channel / 255d;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B) > .179;
        }

        /// <summary>把 "#RRGGBB" 解析成颜色。空串或格式不对都返回 false。</summary>
        public static bool TryParseAccent(string? hex, out Color color)
        {
            color = default;

            if (String.IsNullOrWhiteSpace(hex))
                return false;

            try
            {
                if (ColorConverter.ConvertFromString(hex) is Color parsed)
                {
                    color = parsed;
                    return true;
                }
            }
            catch
            {
                // 格式不对就当没设
            }

            return false;
        }
    }
}
