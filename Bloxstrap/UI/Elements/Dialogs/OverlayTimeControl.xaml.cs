using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bloxstrap.UI.Elements.Dialogs;

public partial class OverlayTimeControl : UserControl, IDisposable
{
    private readonly DispatcherTimer _refresh = new(DispatcherPriority.Background);
    private readonly Stopwatch? _elapsed;
    private bool _disposed;
    private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    internal OverlayTimeControl(bool stopwatch)
    {
        InitializeComponent();
        if (stopwatch)
        {
            _elapsed = new();
            ClockFace.Visibility = Visibility.Collapsed;
            StopwatchFace.Visibility = Visibility.Visible;
            TimerReset.Content = Local("重置", "Reset");
        }
        _refresh.Tick += (_, _) => UpdateFace();
        IsVisibleChanged += (_, _) => UpdateFace();
        UpdateFace();
    }

    private void UpdateFace()
    {
        _refresh.Stop();
        if (_disposed) return;
        int ms;
        if (_elapsed is null)
        {
            var now = DateTime.Now;
            OverlayClock.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            OverlayDate.Text = now.ToString(Local("M月d日  dddd", "ddd, MMM d"), CultureInfo.CurrentUICulture);
            ms = now.Millisecond;
        }
        else
        {
            var t = _elapsed.Elapsed;
            TimerValue.Text = $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
            TimerStart.Content = _elapsed.IsRunning ? Local("暂停", "Pause") : t == TimeSpan.Zero ? Local("开始", "Start") : Local("继续", "Resume");
            if (!_elapsed.IsRunning) return;
            ms = t.Milliseconds;
        }
        // Only redraw on the next change of a displayed second. Stopwatch continues off screen.
        if (!IsVisible) return;
        _refresh.Interval = TimeSpan.FromMilliseconds(1005 - ms);
        _refresh.Start();
    }

    private void ToggleTimer(object sender, RoutedEventArgs e)
    {
        if (_elapsed is null) return;
        if (_elapsed.IsRunning) _elapsed.Stop(); else _elapsed.Start();
        UpdateFace();
    }
    private void ResetTimer(object sender, RoutedEventArgs e) { _elapsed?.Reset(); UpdateFace(); }
    public void Dispose() { _disposed = true; _refresh.Stop(); _elapsed?.Stop(); }
}
