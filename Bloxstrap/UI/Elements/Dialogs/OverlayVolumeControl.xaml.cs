using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bloxstrap.UI.Elements.Dialogs;

public partial class OverlayVolumeControl : UserControl, IDisposable
{
    private readonly int _gameId;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private CancellationTokenSource? _visible;
    private float? _pending;
    private bool _busy, _updating;
    private double _lastAudible = 65;

    private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    internal OverlayVolumeControl(int gameId)
    {
        InitializeComponent();
        _gameId = gameId;
        AutomationProperties.SetName(Level, Strings.Overlay_Volume);
        Waiting.Text = Local("正在等待游戏音频…", "Waiting for game audio…");
        Level.ValueChanged += LevelChanged;
        ShowLevel(_gameId == 0 ? _lastAudible : null);
        if (_gameId <= 0) return;

        _timer.Tick += Tick;
        IsVisibleChanged += VisibilityChanged;
    }

    private void ShowLevel(double? percent)
    {
        Level.IsEnabled = MuteButton.IsEnabled = percent.HasValue;
        Level.Visibility = Percent.Visibility = percent.HasValue ? Visibility.Visible : Visibility.Collapsed;
        Waiting.Visibility = percent.HasValue ? Visibility.Collapsed : Visibility.Visible;
        _updating = true;
        try { Level.Value = percent ?? 0; }
        finally { _updating = false; }
        UpdateLabel();
    }

    private void UpdateLabel()
    {
        bool muted = Level.IsEnabled && Level.Value == 0;
        if (Level.Value > 0) _lastAudible = Level.Value;
        Percent.Text = $"{Level.Value:0}%";
        Waves.Visibility = muted ? Visibility.Collapsed : Visibility.Visible;
        Muted.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;
        string action = muted ? Local("取消静音", "Unmute") : Local("静音", "Mute");
        MuteButton.ToolTip = action;
        AutomationProperties.SetName(MuteButton, action);
    }

    private void ToggleMute(object sender, RoutedEventArgs e)
    {
        if (Level.IsEnabled) Level.Value = Level.Value == 0 ? _lastAudible : 0;
    }

    private void LevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || !Level.IsEnabled) return;
        UpdateLabel();
        if (_visible is null) return;

        // 拖动只保留最新值，不随每个像素重复枚举音频会话。
        bool first = !_pending.HasValue;
        _pending = (float)(e.NewValue / 100);
        if (_busy || !first) return;
        if (Level.IsMouseCaptureWithin) Schedule(45);
        else _ = SyncAsync();
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Stop();
        if (!IsVisible) return;
        _visible = new();
        ShowLevel(null);
        _ = SyncAsync();
    }

    private void Schedule(int milliseconds)
    {
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _timer.Start();
    }

    private void Tick(object? sender, EventArgs e) => _ = SyncAsync();

    private async Task SyncAsync()
    {
        if (_busy || _visible is null) return;
        _timer.Stop();
        var token = _visible.Token;
        var requested = _pending;
        _pending = null;
        _busy = true;
        float? actual = null;
        try
        {
            actual = await Task.Run(() => GameSessionVolume.Access(_gameId, requested), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
        finally { _busy = false; }

        if (_visible is null) return;
        // 读写始终串行。若隐藏后已经重新打开，先重新读取，不沿用旧结果。
        if (token.IsCancellationRequested)
        {
            _ = SyncAsync();
            return;
        }
        if (!_pending.HasValue && !Level.IsMouseCaptureWithin)
            ShowLevel(actual is >= 0 and <= 1 ? Math.Round(actual.Value * 100) : null);
        Schedule(_pending.HasValue ? 45 : 1500);
    }

    private void Stop()
    {
        _timer.Stop();
        _pending = null;
        _visible?.Cancel();
        _visible?.Dispose();
        _visible = null;
    }

    public void Dispose()
    {
        IsVisibleChanged -= VisibilityChanged;
        _timer.Tick -= Tick;
        Level.ValueChanged -= LevelChanged;
        MuteButton.Click -= ToggleMute;
        Stop();
    }
}
