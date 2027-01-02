using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Bloxstrap.UI.Elements.Dialogs;

// Independent game workspace: no dependency on the server ball, a login or activity logs.
public partial class GameOverlayWindow : Window
{
    private const int PanelKey = 2;
    private const uint TildeKey = 0xC0;
    private const uint ShiftNoRepeat = 0x4004;
    private const int WmHotKey = 0x0312;
    private static GameOverlayWindow? _preview;
    private readonly int _gameId;
    private readonly Stopwatch _stopwatch = new();
    private readonly DispatcherTimer _focus = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private HwndSource? _source;
    private IntPtr _gameWindow;
    private bool _registered, _ending, _positioned;
    private long _retryAt;
    private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    internal GameOverlayWindow(int gameId)
    {
        _gameId = gameId;
        InitializeComponent();
        Title = "Luckstrap · " + Local("游戏内悬浮窗", "Game overlay");
        WindowLabel.Text = gameId == 0 ? Local("游戏内悬浮窗 · 预览", "Game overlay · Preview") : Local("游戏内悬浮窗", "Game overlay");
        Shortcut.Text = gameId == 0 ? "Esc" : "Shift + ~";
        WidgetLabel.Text = Local("组件", "Widgets");
        MusicWidget.Content = Local("音乐", "Music");
        ClockWidget.Content = Local("时钟", "Clock");
        TimerWidget.Content = TimerTitle.Text = Local("秒表", "Stopwatch");
        TimerReset.Content = Local("重置", "Reset");
        ShowMusic.Content = Local("+ 添加音乐组件", "+ Add music widget");
        Footer.Text = gameId == 0 ? Local("预览关闭后停止播放", "Closing the preview stops music") : Local("Esc 返回游戏 · 音乐继续播放", "Esc to return · Music keeps playing");
        CloseGameOverlay.ToolTip = gameId == 0 ? Strings.Common_Close : Local("返回游戏", "Return to game");
        System.Windows.Automation.AutomationProperties.SetName(CloseGameOverlay, (string)CloseGameOverlay.ToolTip);
        RefreshTime();
        _clock.Tick += (_, _) => RefreshTime();
        IsVisibleChanged += (_, _) => { if (IsVisible) { RefreshTime(); _clock.Start(); } else _clock.Stop(); };
    }

    internal static void ShowPreview(Window? owner)
    {
        if (owner is null) return;
        if (_preview is { } current) { current.Activate(); return; }
        var window = new GameOverlayWindow(0) { Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        _preview = window;
        window.Closed += (_, _) => _preview = null;
        window.Width = Math.Min(window.Width, SystemParameters.WorkArea.Width - 16);
        window.Height = Math.Min(window.Height, SystemParameters.WorkArea.Height - 16);
        window.Show();
    }

    internal void Listen()
    {
        if (_gameId <= 0 || _source is not null || _ending) return;
        // Create a hidden target for WM_HOTKEY without displaying a ball or stealing focus.
        IntPtr handle = new WindowInteropHelper(this).EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        if (_source is null) return;
        _source.AddHook(HandleMessage);
        _focus.Tick += SyncHotkey;
        SyncHotkey(null, EventArgs.Empty);
        _focus.Start();
    }

    internal static bool AllowPanelKey(int game, int foreground, bool panel) => game > 0 && (foreground == game || panel);

    private bool InForeground()
    {
        if (_source is null || _ending || !IsEnabled) return false;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out int pid);
        if (pid == _gameId) _gameWindow = hwnd;
        return AllowPanelKey(_gameId, pid, hwnd == _source.Handle);
    }

    private void SyncHotkey(object? sender, EventArgs e)
    {
        if (_source is null || _ending) return;
        if (!InForeground())
        {
            if (_registered) UnregisterHotKey(_source.Handle, PanelKey);
            _registered = false;
            // The native file picker belongs to this process. Never hide its owner while selecting songs.
            var active = GetForegroundWindow();
            GetWindowThreadProcessId(active, out int activePid);
            if (IsVisible && IsEnabled && !IsActive && active != IntPtr.Zero && activePid != Environment.ProcessId) Hide();
            return;
        }
        if (_registered || Environment.TickCount64 < _retryAt) return;
        _registered = RegisterHotKey(_source.Handle, PanelKey, ShiftNoRepeat, TildeKey);
        if (!_registered)
        {
            if (_retryAt == 0) App.Logger.WriteLine(nameof(GameOverlayWindow), "Shift + ~ is already in use.");
            _retryAt = Environment.TickCount64 + 5000;
        }
    }

    private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmHotKey || wParam.ToInt64() != PanelKey || !_registered || !InForeground()) return IntPtr.Zero;
        handled = true;
        if (IsVisible) ReturnToGame();
        else
        {
            if (!_positioned)
            {
                Rect work = SystemParameters.WorkArea;
                if (_gameWindow != IntPtr.Zero && _source?.CompositionTarget is { } target)
                {
                    var bounds = System.Windows.Forms.Screen.FromHandle(_gameWindow).WorkingArea;
                    var scale = target.TransformFromDevice;
                    work = new Rect(scale.Transform(new Point(bounds.Left, bounds.Top)), scale.Transform(new Point(bounds.Right, bounds.Bottom)));
                }
                Width = Math.Min(800, Math.Max(1, work.Width - 16));
                Height = Math.Min(438, Math.Max(1, work.Height - 16));
                Left = work.Left + (work.Width - Width) / 2;
                Top = work.Top + (work.Height - Height) / 2;
                _positioned = true;
            }
            Show();
            Activate();
            CloseGameOverlay.Focus();
        }
        return IntPtr.Zero;
    }

    private void ReturnToGame()
    {
        if (_gameId == 0) { Close(); return; }
        Hide();
        if (_gameWindow == IntPtr.Zero) return;
        GetWindowThreadProcessId(_gameWindow, out int pid);
        if (pid == _gameId) SetForegroundWindow(_gameWindow);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        ReturnToGame();
    }
    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
    private void Dismiss_Click(object sender, RoutedEventArgs e) => ReturnToGame();
    private void WidgetsChanged(object sender, RoutedEventArgs e)
    {
        if (MusicWidget is null || ClockWidget is null || TimerWidget is null) return;
        EmptyMusic.Visibility = MusicWidget.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        TimeColumn.Visibility = ClockWidget.IsChecked == true || TimerWidget.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }
    private void AddMusicWidget(object sender, RoutedEventArgs e) => MusicWidget.IsChecked = true;
    private void RefreshTime()
    {
        var now = DateTime.Now;
        OverlayClock.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        OverlayDate.Text = now.ToString(Local("M月d日 dddd", "ddd, MMM d"), CultureInfo.CurrentUICulture);
        var t = _stopwatch.Elapsed;
        TimerValue.Text = $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        TimerStart.Content = _stopwatch.IsRunning ? Local("暂停", "Pause") : t == TimeSpan.Zero ? Local("开始", "Start") : Local("继续", "Resume");
    }
    private void ToggleTimer(object sender, RoutedEventArgs e)
    {
        if (_stopwatch.IsRunning) _stopwatch.Stop(); else _stopwatch.Start();
        RefreshTime();
    }
    private void ResetTimer(object sender, RoutedEventArgs e) { _stopwatch.Reset(); RefreshTime(); }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_gameId > 0 && !_ending) { e.Cancel = true; ReturnToGame(); }
        base.OnClosing(e);
    }
    internal void EndSession()
    {
        if (_ending) return;
        _ending = true;
        Close();
    }
    protected override void OnClosed(EventArgs e)
    {
        _ending = true;
        _focus.Stop();
        _clock.Stop();
        _stopwatch.Stop();
        if (_source is not null)
        {
            if (_registered) UnregisterHotKey(_source.Handle, PanelKey);
            _source.RemoveHook(HandleMessage);
            _source = null;
        }
        Music.Dispose();
        base.OnClosed(e);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
