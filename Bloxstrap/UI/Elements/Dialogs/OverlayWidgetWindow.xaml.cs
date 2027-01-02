using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace Bloxstrap.UI.Elements.Dialogs;

public partial class OverlayWidgetWindow
{
    private bool _ending;
    private bool _dragging;
    private readonly Action _remove;

    internal event Action? PositionCommitted;
    internal Rect Area { get; set; } = SystemParameters.WorkArea;

    internal OverlayWidgetWindow(string name, string key, Action remove)
    {
        InitializeComponent();
        _remove = remove;
        Heading.Text = name;
        Title = $"Luckstrap · {name}";

        bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        AutomationProperties.SetAutomationId(Keep, "Keep" + key);
        AutomationProperties.SetName(Keep, (zh ? "收起主控时保持显示" : "Keep visible when the toolbar is hidden") + " · " + name);
        Keep.ToolTip = zh ? "锁定后，收起主控仍会显示此窗口" : "Locked windows stay visible when the toolbar is hidden";
        AutomationProperties.SetAutomationId(Remove, "Remove" + key);
        AutomationProperties.SetName(Remove, Strings.Common_Close + " · " + name);
        Remove.ToolTip = Strings.Common_Close;
        PreviewKeyDown += (_, e) =>
        {
            if (_ending || Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Alt)) return;
            var delta = e.Key switch
            {
                Key.Left => new Vector(-12, 0), Key.Right => new Vector(12, 0),
                Key.Up => new Vector(0, -12), Key.Down => new Vector(0, 12), _ => default
            };
            if (delta.LengthSquared == 0) return;
            e.Handled = true;
            Place(Area, new Point(Left, Top) + delta, new Size(Width, Height));
            PositionCommitted?.Invoke();
        };
    }

    internal void Place(Rect bounds, Point desired, Size size)
    {
        if (_ending) return;
        Area = bounds;
        Width = Math.Min(bounds.Width, size.Width);
        Height = Math.Min(bounds.Height, size.Height);
        var pt = GameOverlayWindow.Fit(bounds, desired.X, desired.Y, Width, Height);
        Left = pt.X;
        Top = pt.Y;
        // The non-resizable chrome can keep the original HWND bounds even when
        // WPF has accepted a new Width and Height. Synchronize our own HWND only.
        if (!IsLoaded || !IsVisible || PresentationSource.FromVisual(this) is not HwndSource { CompositionTarget: { } target } source) return;
        var device = target.TransformToDevice;
        var pixels = device.Transform(new Vector(Width, Height));
        int w = (int)Math.Round(pixels.X), h = (int)Math.Round(pixels.Y);
        if (w <= 0 || h <= 0 || !GetWindowRect(source.Handle, out var native)) return;
        if (Math.Abs(native.Right - native.Left - w) <= 1 && Math.Abs(native.Bottom - native.Top - h) <= 1) return;
        const uint noMove = 0x0002, noZOrder = 0x0004, noActivate = 0x0010;
        if (!SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, w, h, noMove | noZOrder | noActivate))
            App.Logger.WriteLine(nameof(OverlayWidgetWindow), $"Could not resize floating window: {Marshal.GetLastWin32Error()}");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeBounds rect);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (_ending || _dragging || !IsVisible || e.LeftButton != MouseButtonState.Pressed) return;
        e.Handled = true;
        _dragging = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // WPF 在进入原生移动循环前会再次检查左键状态。
            return;
        }
        finally
        {
            _dragging = false;
            if (_ending) Close();
        }

        if (_ending || !IsVisible) return;
        Place(Area, new Point(Left, Top), new Size(Width, Height));
        PositionCommitted?.Invoke();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (!_ending) _remove();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_ending)
        {
            e.Cancel = true;
            // 等 WPF 退出 Closing 后再通知主控隐藏窗口，避免同步调用 Hide/Close。
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (!_ending && IsVisible) _remove();
            });
        }
        base.OnClosing(e);
    }

    internal void EndSession()
    {
        if (_ending) return;
        _ending = true;
        Body.Content = null;
        // DragMove 会泵送消息，结束会话时等它返回后再销毁窗口句柄。
        if (!_dragging) Close();
    }
}
