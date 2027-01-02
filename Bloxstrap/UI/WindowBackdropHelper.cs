using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Bloxstrap.UI
{
    /// <summary>
    /// 不依赖第三方包实现 Windows 窗口材质（亚克力 / 毛玻璃 / 纯色调）：
    /// 1. 通知 DWM 在窗口背后做模糊（亚克力或 Mica）；
    /// 2. 在窗口内容最底层插一层半透明主题色 Border，让模糊区域染上当前主题色；
    /// 3. 液态玻璃模式额外加一层顶部高光描边，模拟玻璃边缘折射。
    /// 不注入游戏进程、不 Hook 任何第三方窗口，只对自己的 WPF 窗口生效。
    /// </summary>
    public static class WindowBackdropHelper
    {
        public const string TintLayerName = "__LsBackdropTint";
        public const string GlintLayerName = "__LsBackdropGlint";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowCompositionAttributeData
        {
            public uint Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        private const uint WCA_ACCENT_POLICY = 19;
        private const int ACCENT_DISABLED = 0;
        private const int ACCENT_ENABLE_BLURBEHIND = 3;
        private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMSBT_NONE = 1;
        private const int DWMSBT_MAINWINDOW = 2; // Mica
        private const int DWMSBT_TRANSIENTWINDOW = 3; // Mica Alt / Acrylic-like on Win11

        public static void ApplyToWindow(Window window, Enums.BackdropMode mode, Color baseColor, bool isDark)
        {
            // 先保证窗口本身的底色是透明的，把模糊交给 DWM，把染色交给 TintLayer
            var hwnd = new WindowInteropHelper(window).Handle;

            if (hwnd == IntPtr.Zero)
                return;

            if (SystemParameters.HighContrast || window.Content is not Grid) mode = Enums.BackdropMode.Solid;
            window.MouseMove -= TrackGlint;
            if (mode == Enums.BackdropMode.LiquidGlass && SystemParameters.ClientAreaAnimation)
                window.MouseMove += TrackGlint;
            try
            {
                // Clear both native policies before selecting a new material.
                int dwmNone = DWMSBT_NONE;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref dwmNone, sizeof(int));

                DisableNativeBackdrop(hwnd);

                if (mode == Enums.BackdropMode.Solid)
                {
                    window.Background = new SolidColorBrush(baseColor);
                    HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = baseColor;
                }
                else
                {
                    window.Background = Brushes.Transparent;
                    HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = Colors.Transparent;
                    if (!ApplyNativeBackdrop(hwnd, mode, baseColor))
                    {
                        mode = Enums.BackdropMode.Solid;
                        window.Background = new SolidColorBrush(baseColor);
                        HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = baseColor;
                    }
                }

                AttachOrUpdateLayers(window, mode, baseColor, isDark);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("WindowBackdropHelper::ApplyToWindow", ex.Message);
                window.Background = new SolidColorBrush(baseColor);
            }
        }

        private static void TrackGlint(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (sender is not Window { Content: Grid root } || root.ActualWidth < 1 || root.ActualHeight < 1) return;
            if (root.Children.OfType<Border>().FirstOrDefault(x => x.Name == GlintLayerName)?.BorderBrush is not LinearGradientBrush brush || brush.IsFrozen) return;
            Point p = e.GetPosition(root);
            double x = Math.Clamp(p.X / root.ActualWidth, 0, 1);
            double y = Math.Clamp(p.Y / root.ActualHeight, 0, 1);
            brush.StartPoint = new Point(x * .8, y * .8);
            brush.EndPoint = new Point(1.1 - x * .25, 1.1 - y * .25);
        }

        private static void MakeFramesTransparent(DependencyObject node)
        {
            if (node is Frame f && f.Background is SolidColorBrush scb && scb.Color.A > 0)
                f.Background = Brushes.Transparent;
            else if (node is Frame f2)
                f2.Background = Brushes.Transparent;

            if (node is System.Windows.Controls.Panel p)
            {
                foreach (UIElement child in p.Children)
                    MakeFramesTransparent(child);
            }
        }

        private static void DisableNativeBackdrop(IntPtr hwnd)
        {
            // 清掉可能存在的 ACCENT 策略
            var accent = new AccentPolicy { AccentState = ACCENT_DISABLED, AccentFlags = 0, GradientColor = 0 };
            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttributeData { Attribute = WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static bool ApplyNativeBackdrop(IntPtr hwnd, Enums.BackdropMode mode, Color baseColor)
        {
            if (mode == Enums.BackdropMode.Mica && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            {
                int mica = DWMSBT_MAINWINDOW;
                if (DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref mica, sizeof(int)) == 0)
                    return true;
            }
            // ABGR 格式：低 24 位是 BGR，高 8 位是 Alpha（亚克力混合强度）
            uint alpha = mode switch
            {
                Enums.BackdropMode.LiquidGlass => 0x38,
                Enums.BackdropMode.Acrylic => 0x85,
                Enums.BackdropMode.Mica => 0x99,
                _ => 0xC8
            };
            uint bgr = ((uint)baseColor.B << 16) | ((uint)baseColor.G << 8) | baseColor.R;
            uint argb = (alpha << 24) | bgr;

            var accent = new AccentPolicy
            {
                AccentState = mode == Enums.BackdropMode.Acrylic ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_ENABLE_BLURBEHIND,
                AccentFlags = 2, // 让边框也参与着色
                GradientColor = argb,
                AnimationId = 0
            };

            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttributeData { Attribute = WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
                if (SetWindowCompositionAttribute(hwnd, ref data)) return true;
                if (mode != Enums.BackdropMode.Acrylic) return false;
                accent.AccentState = ACCENT_ENABLE_BLURBEHIND;
                Marshal.StructureToPtr(accent, ptr, false);
                return SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        internal static Color TintColor(Enums.BackdropMode mode, Color basis, Color accent)
        {
            if (mode == Enums.BackdropMode.Solid) return basis;
            // Keep the accent on controls only. Strength adjusts the neutral highlight,
            // not the hue of the window. Explicit custom palettes keep their own base.
            double strength = Math.Clamp(App.Settings.Prop.GlassTintPercent, 0, 100) / 100d;
            double mix = strength * (mode == Enums.BackdropMode.Acrylic ? .095 : mode == Enums.BackdropMode.Mica ? .035 : .065);
            byte Lift(byte channel) => (byte)Math.Round(channel + (255 - channel) * mix);
            return Color.FromRgb(Lift(basis.R), Lift(basis.G), Lift(basis.B));
        }

        internal static void AttachOrUpdateLayers(Window window, Enums.BackdropMode mode, Color baseColor, bool isDark)
        {
            if (window.Content is Grid root) MakeFramesTransparent(root);

            if (window.Content is not Grid panel)
                return;

            int rows = Math.Max(1, panel.RowDefinitions.Count);
            int cols = Math.Max(1, panel.ColumnDefinitions.Count);

            // 1. 主题色半透明染色层（放在最底层）
            var tint = panel.Children.OfType<Border>().FirstOrDefault(b => b.Name == TintLayerName);
            if (tint is null)
            {
                tint = new Border { Name = TintLayerName, IsHitTestVisible = false };
                panel.Children.Insert(0, tint);
            }

            {
                Grid.SetRow(tint, 0);
                Grid.SetColumn(tint, 0);
                Grid.SetRowSpan(tint, rows);
                Grid.SetColumnSpan(tint, cols);
            }

            bool capsule = window is Elements.Dialogs.GameOverlayWindow;
            if (capsule) tint.CornerRadius = new CornerRadius(19);
            byte tintAlpha = mode switch
            {
                // Retain contrast even over a white desktop or a non-composited remote session.
                Enums.BackdropMode.LiquidGlass => (byte)(isDark ? 227 : 218),
                Enums.BackdropMode.Acrylic => (byte)(isDark ? 237 : 229),
                Enums.BackdropMode.Mica => (byte)(isDark ? 244 : 237),
                _ => (byte)255
            };
            if (mode != Enums.BackdropMode.Solid)
            {
                // The workshop slider controls frost density even on pure-white surfaces.
                int strength = Math.Clamp(App.Settings.Prop.GlassTintPercent, 0, 100);
                tintAlpha = (byte)Math.Clamp(tintAlpha + (strength - 50) / 3, 205, 250);
            }
            Color wash = TintColor(mode, baseColor, default);
            wash.A = tintAlpha;
            Color edge = Color.FromArgb(tintAlpha,baseColor.R,baseColor.G,baseColor.B);
            tint.Background = mode switch
            {
                Enums.BackdropMode.LiquidGlass => new RadialGradientBrush(wash,edge) { Center = new Point(.12,.12), GradientOrigin = new Point(.12,.12), RadiusX = .85, RadiusY = 1.1 },
                Enums.BackdropMode.Acrylic => new LinearGradientBrush(wash,edge,45),
                _ => new SolidColorBrush(wash)
            };
            Panel.SetZIndex(tint, -10);

            // 2. 液态玻璃高光折射描边层（最上层，不拦截鼠标）
            var glint = panel.Children.OfType<Border>().FirstOrDefault(b => b.Name == GlintLayerName);
            if (glint is null)
            {
                glint = new Border { Name = GlintLayerName, IsHitTestVisible = false, CornerRadius = new CornerRadius(8) };
                panel.Children.Add(glint);
            }

            {
                Grid.SetRow(glint, 0);
                Grid.SetColumn(glint, 0);
                Grid.SetRowSpan(glint, rows);
                Grid.SetColumnSpan(glint, cols);
            }

            Panel.SetZIndex(glint, 10000);
            glint.Margin = new Thickness(1);
            if (capsule) glint.CornerRadius = new CornerRadius(18);

            if (mode == Enums.BackdropMode.LiquidGlass)
            {
                var brush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(48, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(28, 255, 255, 255), 0.35),
                        new GradientStop(Color.FromArgb(14, 255, 255, 255), 0.7),
                        new GradientStop(Color.FromArgb(60, 255, 255, 255), 1.0)
                    }
                };
                if (!SystemParameters.ClientAreaAnimation) brush.Freeze();
                glint.Background = null;
                glint.BorderBrush = brush;
                glint.BorderThickness = capsule ? new Thickness(1) : new Thickness(0,1,0,0);
            }
            else
            {
                glint.Background = null;
                glint.BorderThickness = new Thickness(0);
                glint.BorderBrush = Brushes.Transparent;
            }
        }
    }
}
