using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloxstrap.Integrations;

namespace Bloxstrap.UI.Elements.Dialogs;

public partial class GameOverlayWindow
{
    private const int PanelKey = 2;
    private const uint TildeKey = 0xC0;
    private const uint ShiftNoRepeat = 0x4004;
    private const int WmHotKey = 0x0312;
    private static GameOverlayWindow? _preview;
    private readonly int _gameId;
    private readonly ActivityWatcher? _activity;
    private readonly Stopwatch _stopwatch = new();
    private readonly DispatcherTimer _focus = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private HwndSource? _source;
    private ServerOverlayWindow? _ball;
    private OverlayBrowserControl? _browser;
    private IntPtr _gameWindow;
    private bool _registered, _ending, _updating, _hubOpen, _foreground;
    private long _retryAt;
    private Rect _area = SystemParameters.WorkArea;
    private readonly List<Widget> _widgets = new();
    private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    private sealed record Widget(string Id, CheckBox Switch, CheckBox Pin, ContentControl? Slot, FrameworkElement? Control, Size Size)
    {
        public OverlayWidgetWindow? Host { get; set; }
        public bool Enabled => Switch.IsChecked == true;
        public bool Pinned => Pin.IsChecked == true;
    }

    internal GameOverlayWindow(int gameId, ActivityWatcher? activity = null)
    {
        _gameId = gameId;
        _activity = activity;
        InitializeComponent();
        Title = "Luckstrap · " + Local("游戏主控", "Game controls");
        WindowLabel.Text = gameId == 0 ? Local("游戏主控预览", "Game controls preview") : Local("游戏主控", "Game controls");
        HideHub.Content = Local("收起", "Hide") + (gameId == 0 ? "   Esc" : "   Shift + ~");
        WidgetLabel.Text = Local("显示组件", "Widgets");
        PinLabel.Text = Local("常驻", "Pin");
        ShowMusic.Content = Local("显示音乐", "Show music");
        TimerReset.Content = Local("重置", "Reset");
        Describe(ResetLayout, Local("重置窗口位置", "Reset window positions"));
        Describe(CloseGameOverlay, gameId == 0 ? Local("结束预览", "End preview") : Local("收起主控，保留常驻组件", "Hide controls and keep pinned widgets"));
        BallWidget.IsChecked = PinBall.IsChecked = gameId > 0 && App.Settings.Prop.ShowServerOverlay;
        Add(new("Music", MusicWidget, PinMusic, MusicSlot, Music, new Size(510, 410)), Local("音乐", "Music"));
        Add(new("Browser", BrowserWidget, PinBrowser, null, null, new Size(780, 540)), Local("浏览器", "Browser"));
        Add(new("Ball", BallWidget, PinBall, null, null, default), Local("性能悬浮球", "Performance ball"));
        Add(new("Clock", ClockWidget, PinClock, ClockSlot, ClockBody, new Size(216, 128)), Local("时钟", "Clock"));
        Add(new("Timer", TimerWidget, PinTimer, TimerSlot, TimerBody, new Size(230, 148)), Local("秒表", "Stopwatch"));
        Music.OpenInBrowser += OpenSong;
        _clock.Tick += (_, _) => RefreshTime();
        RefreshTime();
    }

    private static void Describe(FrameworkElement element, string label)
    {
        element.ToolTip = label;
        AutomationProperties.SetName(element, label);
    }
    private void Add(Widget item, string name)
    {
        _widgets.Add(item);
        item.Switch.Content = name;
        Describe(item.Switch, name);
        Describe(item.Pin, Local("常驻", "Pin ") + name + Local("，收起主控后继续显示", " after hiding the controls"));
        item.Pin.IsEnabled = item.Enabled;
        item.Switch.Checked += WidgetChanged;
        item.Switch.Unchecked += WidgetChanged;
        item.Pin.Checked += WidgetChanged;
        item.Pin.Unchecked += WidgetChanged;
    }
    private void WidgetChanged(object sender, RoutedEventArgs e)
    {
        if (_ending || _updating) return;
        ShowWidgets();
        if (sender == BrowserWidget && BrowserWidget.IsChecked == true)
            _widgets.First(w => w.Switch == BrowserWidget).Host?.Activate();
    }

    internal static void ShowPreview(Window? owner)
    {
        if (owner is null) return;
        if (_preview is { } current) { current.OpenHub(); return; }
        var window = new GameOverlayWindow(0) { Owner = owner };
        _preview = window;
        window.Closed += (_, _) => _preview = null;
        window._foreground = true;
        window.ArrangeArea(SystemParameters.WorkArea);
        window.OpenHub();
    }

    internal void Listen()
    {
        if (_gameId <= 0 || _source is not null || _ending) return;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle());
        if (_source is null) return;
        _source.AddHook(HandleMessage);
        ArrangeArea(SystemParameters.WorkArea);
        // The server ball owns its own shortcut even when it starts hidden.
        new WindowInteropHelper(GetBall()).EnsureHandle();
        _focus.Tick += SyncHotkey;
        SyncHotkey(null, EventArgs.Empty);
        _focus.Start();
    }

    private ServerOverlayWindow GetBall()
    {
        if (_ball is not null) return _ball;
        var ball = _gameId == 0 ? ServerOverlayWindow.CreateBallPreview() : new ServerOverlayWindow(_activity, _gameId);
        _ball = ball;
        ball.SetGameArea(_area);
        ball.ToggleRequested += () =>
        {
            if (!_foreground || _ending) return;
            bool show = !ball.IsVisible;
            _updating = true;
            BallWidget.IsChecked = show;
            PinBall.IsChecked = show && (!_hubOpen || PinBall.IsChecked == true);
            _updating = false;
            ShowWidgets();
        };
        ball.Closed += (_, _) => { _ball = null; if (!_ending) BallWidget.IsChecked = false; };
        return ball;
    }

    private OverlayWidgetWindow GetHost(Widget item)
    {
        if (item.Host is { } existing) return existing;
        var host = new OverlayWidgetWindow(item.Switch.Content.ToString()!, item.Id, () => item.Switch.IsChecked = false);
        item.Host = host;
        host.Keep.IsChecked = item.Pinned;
        host.Keep.Checked += (_, _) => { if (!_updating) item.Pin.IsChecked = true; };
        host.Keep.Unchecked += (_, _) => { if (!_updating) item.Pin.IsChecked = false; };
        host.KeyDown += OnKey;
        if (item.Switch == BrowserWidget) host.Body.Content = _browser = new OverlayBrowserControl();
        PlaceHost(item);
        return host;
    }

    private void PlaceHost(Widget item)
    {
        var point = item.Id switch
        {
            "Clock" => new Point(_area.Right - item.Size.Width - 18, _area.Top + 24),
            "Timer" => new Point(_area.Right - item.Size.Width - 18, _area.Bottom - item.Size.Height - 24),
            "Music" => new Point(_area.Left + 22, _area.Bottom - item.Size.Height - 22),
            _ => new Point(_area.Left + 18, _area.Top + 32)
        };
        item.Host?.Place(_area, point, item.Size);
    }

    internal static Point Fit(Rect area, double left, double top, double width, double height) =>
        new(Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - height)));
    private void ArrangeArea(Rect area)
    {
        _area = area;
        Width = Math.Min(820, Math.Max(1, area.Width - 16));
        Height = Math.Min(480, Math.Max(1, area.Height - 16));
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        foreach (var item in _widgets) PlaceHost(item);
        _ball?.SetGameArea(area);
    }

    internal static bool ShouldShow(bool hub, bool enabled, bool pinned, bool foreground) =>
        foreground && enabled && (hub || pinned);

    private static void SetVisible(Window? window, bool show)
    {
        if (window is null || window.IsVisible == show) return;
        if (show) window.Show(); else window.Hide();
    }

    // Transfer the same controls instead of constructing duplicate players or timers. Floating
    // windows have no WPF Owner: hiding an owner would also hide its pinned child windows.
    private void ShowWidgets()
    {
        if (_updating || _ending) return;
        _updating = true;
        try
        {
            foreach (var item in _widgets)
            {
                item.Pin.IsEnabled = item.Enabled;
                if (!item.Enabled) item.Pin.IsChecked = false;
                bool visible = ShouldShow(_hubOpen, item.Enabled, item.Pinned, _foreground);
                if (item.Switch == BallWidget)
                {
                    SetVisible(visible ? GetBall() : _ball, visible);
                    continue;
                }
                bool floating = item.Slot is null || item.Pinned;
                if (item.Slot is { } slot)
                {
                    if (floating)
                    {
                        if (slot.Content is not null) slot.Content = null;
                        var host = GetHost(item);
                        if (host.Body.Content is null) host.Body.Content = item.Control;
                    }
                    else
                    {
                        if (item.Host is { } old && old.Body.Content is not null) old.Body.Content = null;
                        if (slot.Content is null) slot.Content = item.Control;
                    }
                    slot.Visibility = !floating && item.Enabled ? Visibility.Visible : Visibility.Collapsed;
                }
                if (visible && floating) GetHost(item);
                if (item.Host is { } existing)
                {
                    existing.Keep.IsChecked = item.Pinned;
                    SetVisible(existing, visible && floating);
                }
            }
            bool detached = PinMusic.IsChecked == true;
            ShowMusic.Visibility = MusicSlot.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            ShowMusic.Content = detached ? Local("将音乐收回主控", "Dock music here") : Local("显示音乐", "Show music");
            if (_foreground && (_hubOpen || PinTimer.IsChecked == true || PinClock.IsChecked == true))
            { RefreshTime(); _clock.Start(); }
            else _clock.Stop();
        }
        finally { _updating = false; }
    }

    private void OpenSong(Uri address)
    {
        if (_ending || !address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps || address.Host != "music.163.com" || !address.IsDefaultPort) return;
        BrowserWidget.IsChecked = true;
        if (!_hubOpen) PinBrowser.IsChecked = true;
        ShowWidgets();
        _browser?.OpenAddress(address);
        _widgets.First(w => w.Switch == BrowserWidget).Host?.Activate();
    }
    private void OpenHub()
    {
        _hubOpen = true;
        Show();
        ShowWidgets();
        Activate();
    }
    private void CollapseHub()
    {
        _hubOpen = false;
        Hide();
        ShowWidgets();
        if (_gameId == 0 || _gameWindow == IntPtr.Zero) return;
        GetWindowThreadProcessId(_gameWindow, out int pid);
        if (pid == _gameId) SetForegroundWindow(_gameWindow);
    }
    internal static bool AllowPanelKey(int game, int foreground, bool panel) => game > 0 && (foreground == game || panel);
    private bool InForeground()
    {
        if (_source is null || _ending) return false;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out int pid);
        if (pid == _gameId)
        {
            _gameWindow = hwnd;
            if (_source.CompositionTarget is { } target)
            {
                var bounds = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                var scale = target.TransformFromDevice;
                var work = new Rect(scale.Transform(new Point(bounds.Left, bounds.Top)), scale.Transform(new Point(bounds.Right, bounds.Bottom)));
                if (_area != work) ArrangeArea(work);
            }
        }
        bool ours = pid == Environment.ProcessId && (hwnd == _source.Handle || _ball?.IsActive == true || _widgets.Any(w => w.Host?.IsActive == true));
        return AllowPanelKey(_gameId, pid, ours);
    }
    private void SyncHotkey(object? sender, EventArgs e)
    {
        if (_source is null || _ending) return;
        bool current = InForeground();
        if (!current)
        {
            if (_registered) UnregisterHotKey(_source.Handle, PanelKey);
            _registered = false;
            var hwnd = GetForegroundWindow();
            GetWindowThreadProcessId(hwnd, out int pid);
            // A native file picker belongs to this process. Leave its owner where it is.
            if (_foreground && hwnd != IntPtr.Zero && pid != Environment.ProcessId)
            {
                _foreground = false;
                _hubOpen = false;
                Hide();
                ShowWidgets();
            }
            return;
        }
        if (!_foreground) { _foreground = true; ShowWidgets(); }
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
        if (_hubOpen) CollapseHub(); else OpenHub();
        return IntPtr.Zero;
    }
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_hubOpen) return;
        e.Handled = true;
        CollapseHub();
    }
    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        var point = Fit(_area, Left, Top, Width, Height);
        Left = point.X; Top = point.Y;
    }
    private void ShowMusic_Click(object sender, RoutedEventArgs e) { PinMusic.IsChecked = false; MusicWidget.IsChecked = true; }
    private void Hide_Click(object sender, RoutedEventArgs e) => CollapseHub();
    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        if (_gameId == 0) EndSession(); else CollapseHub();
    }
    private void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        ArrangeArea(_area);
        _ball?.ResetBallPosition();
    }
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
        if (_gameId > 0 && !_ending) { e.Cancel = true; CollapseHub(); }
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
        _focus.Stop(); _clock.Stop(); _stopwatch.Stop();
        if (_source is not null)
        {
            if (_registered) UnregisterHotKey(_source.Handle, PanelKey);
            _source.RemoveHook(HandleMessage);
            _source = null;
        }
        Music.OpenInBrowser -= OpenSong;
        Music.Dispose();
        _browser?.Dispose();
        foreach (var item in _widgets) item.Host?.EndSession();
        _ball?.Close();
        base.OnClosed(e);
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
