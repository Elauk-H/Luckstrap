using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Bloxstrap.Integrations;

namespace Bloxstrap.UI.Elements.Dialogs;

// The toolbar owns the session, not the other HWNDs. A hidden WPF owner would also
// hide its locked tools, so each tool has its own top-level window and lifetime.
public partial class GameOverlayWindow
{
    private const int PanelKey = 2;
    private const uint TildeKey = 0xC0, ShiftNoRepeat = 0x4004;
    private const int WmHotKey = 0x0312;
    private static GameOverlayWindow? _preview;
    private readonly int _gameId;
    private readonly ActivityWatcher? _activity;
    private readonly OverlayLayoutStore _layout;
    private const double ToolbarWidth = 330, ToolbarHeight = 38;
    private static readonly Size MiniPlayer = new(332, 176), MusicLibrary = new(640, 460);
    private readonly DispatcherTimer _minute = new(DispatcherPriority.Background);
    private readonly DispatcherTimer _focus = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _save = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(240) };
    private readonly List<Widget> _widgets = new();
    private readonly Widget _ballTool, _browserTool, _musicTool;
    private bool _directPlayer, _previewOpened, _songPageRequested;
    private Rect _monitorArea = SystemParameters.WorkArea;
    private (int Width, int Height) _nativeSize;
    private HwndSource? _source;
    private ServerOverlayWindow? _ball;
    private IntPtr _gameWindow;
    private bool _registered, _ending, _updating, _hubOpen, _foreground, _dragging;
    private long _retryAt;
    private int _saveFailures;
    private Rect _area = SystemParameters.WorkArea;
    private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    private sealed class Widget(string id, CheckBox button, string title, Size size)
    {
        internal readonly string Id = id;
        internal readonly CheckBox Button = button;
        internal readonly string Title = title;
        internal readonly Size Size = size;
        internal bool Enabled => Button.IsChecked == true;
        internal bool Locked;
        internal OverlayWidgetWindow? Host;
        // Expanding a player near an edge may temporarily move it. Preserve its small-window anchor.
        internal Vector? CompactOffset;
    }

    internal GameOverlayWindow(int gameId, ActivityWatcher? activity = null)
    {
        _gameId = gameId;
        _activity = activity;
        // Preview and gameplay never overwrite one another's choices or register duplicate shortcuts.
        _layout = new OverlayLayoutStore(Path.Combine(Paths.Base, gameId == 0 ? "OverlayLayout.preview.json" : "OverlayLayout.json"));
        InitializeComponent();
        Title = "Luckstrap · " + (gameId == 0 ? Local("工具条预览", "Toolbar preview") : Local("游戏工具条", "Game toolbar"));
        Describe(ResetLayout, Local("重置窗口位置", "Reset window positions"));
        Describe(HideHub, Local("收起工具条，保留锁定窗口", "Hide toolbar and keep locked windows") + "  (Shift + ~ / Esc)");
        Describe(CloseGameOverlay, Local("结束预览", "End preview"));
        DragGrip.ToolTip = Local("拖动工具条", "Drag toolbar");
        if (gameId != 0) CloseGameOverlay.Visibility = Visibility.Collapsed;
        Add("Volume", VolumeWidget, Local("游戏音量", "Game volume"), 260, 112);
        _musicTool = Add("Music", MusicWidget, Local("音乐", "Music"), MiniPlayer.Width, MiniPlayer.Height);
        _browserTool = Add("Browser", BrowserWidget, Local("浏览器", "Browser"), 780, 540);
        _ballTool = Add("Ball", BallWidget, Local("性能球", "Stats"), 72, 72);
        Add("Clock", ClockWidget, Local("时钟", "Clock"), 216, 128);
        Add("Timer", TimerWidget, Local("秒表", "Timer"), 230, 148);
        _save.Tick += (_, _) => FlushLayout();
        _minute.Tick += (_, _) => RefreshClock();
        IsVisibleChanged += (_, _) => RefreshClock();
        Loaded += (_, _) => ShapeToolbar();
        SizeChanged += (_, _) => ShapeToolbar();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(ShapeToolbar, DispatcherPriority.Loaded);
        ArrangeArea(_area);
    }

    internal static (string Text, TimeSpan Delay) ClockReading(DateTime now) =>
        (now.ToString("HH:mm", CultureInfo.InvariantCulture),
         TimeSpan.FromTicks(TimeSpan.TicksPerMinute - now.Ticks % TimeSpan.TicksPerMinute));

    private void RefreshClock()
    {
        _minute.Stop();
        if (_ending || !IsVisible) return;
        var reading = ClockReading(DateTime.Now);
        ToolbarTime.Text = reading.Text;
        AutomationProperties.SetHelpText(ClockWidget, reading.Text);
        _minute.Interval = reading.Delay + TimeSpan.FromMilliseconds(20);
        _minute.Start();
    }

    // Clip this HWND, including its DWM material, rather than just painting
    // a rounded rectangle over an opaque native window. Coordinates are pixels.
    private void ShapeToolbar()
    {
        if (_ending || !IsLoaded) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width < 1 || height < 1 || _nativeSize == (width, height)) return;
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, height, height);
        if (region == IntPtr.Zero) return;
        _nativeSize = (width, height);
        // Windows takes ownership on success only.
        if (SetWindowRgn(hwnd, region, true) == 0)
        {
            _nativeSize = default;
            DeleteObject(region);
        }
    }

    private static void Describe(FrameworkElement element, string label)
    {
        element.ToolTip = label;
        AutomationProperties.SetName(element, label);
    }

    private Widget Add(string id, CheckBox button, string title, double width, double height)
    {
        var item = new Widget(id, button, title, new Size(width, height));
        _widgets.Add(item);
        // Content is the vector glyph (or the live time), not a second row of text.
        Describe(button, title);
        var saved = _layout.Get(id);
        bool defaultBall = id == "Ball" && _gameId > 0 && App.Settings.Prop.ShowServerOverlay;
        button.IsChecked = saved?.Enabled ?? defaultBall;
        item.Locked = saved?.Locked ?? defaultBall;
        button.Checked += (_, _) => ChangeSelection(item);
        button.Unchecked += (_, _) => ChangeSelection(item);
        return item;
    }

    private static GameOverlayWindow ForLauncher(Window owner)
    {
        if (_preview is { } current) return current;
        var window = new GameOverlayWindow(0) { Owner = owner, _foreground = true };
        _preview = window;
        owner.PreviewKeyDown += window.OnPreviewShortcut;
        window.Closed += (_, _) => { owner.PreviewKeyDown -= window.OnPreviewShortcut; _preview = null; };
        return window;
    }

    internal static void ShowPreview(Window? owner)
    {
        if (owner is not null) ForLauncher(owner).OpenHub();
    }

    // Reuse one player in the launcher. Opening music must not also reveal the
    // toolbar or a previously open set of widgets from the preview layout.
    internal static void ShowPlayer(Window owner)
    {
        var session = ForLauncher(owner);
        session._directPlayer = !session._hubOpen;
        session.Enable(session._musicTool, lockIfHidden: false);
        if (session._musicTool.Host is not { } host || host.Body.Content is not OverlayMusicControl player) return;
        player.SetExpanded(true);
        host.Activate();
        if (player.CloudQuery.IsVisible) player.CloudQuery.Focus();
    }

    private void OnPreviewShortcut(object sender, KeyEventArgs e)
    {
        if (_ending || _gameId != 0 || e.Key != Key.Oem3 || Keyboard.Modifiers != ModifierKeys.Shift) return;
        e.Handled = true;
        if (!e.IsRepeat) ToggleHub();
    }

    internal void Listen()
    {
        if (_gameId <= 0 || _source is not null || _ending) return;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle());
        if (_source is null) return;
        _source.AddHook(HandleMessage);
        // Ctrl+Shift+L must work even when no tools have been opened yet.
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
        if (_layout.Get("Ball") is { } saved) ball.BallOffset = new Vector(saved.X, saved.Y);
        ball.AttachHub(() => BallWidget.IsChecked = false);
        BindLock(_ballTool, ball.KeepBall);
        ball.PositionCommitted += () => Remember(_ballTool);
        ball.KeyDown += OnKey;
        ball.ToggleRequested += () =>
        {
            if (_ending || !_foreground) return;
            if (ball.IsVisible) BallWidget.IsChecked = false;
            else Enable(_ballTool, lockIfHidden: true);
        };
        ball.Closed += (_, _) =>
        {
            _ball = null;
            if (!_ending) BallWidget.IsChecked = false;
        };
        return ball;
    }

    private void BindLock(Widget item, CheckBox control)
    {
        control.IsChecked = item.Locked;
        void Changed(object sender, RoutedEventArgs e)
        {
            if (_updating || _ending || !item.Enabled) return;
            item.Locked = control.IsChecked == true;
            Remember(item);
            ShowWidgets();
        }
        control.Checked += Changed;
        control.Unchecked += Changed;
    }

    private OverlayWidgetWindow GetHost(Widget item)
    {
        if (item.Host is { } existing) return existing;
        var host = new OverlayWidgetWindow(item.Title, item.Id, () => item.Button.IsChecked = false);
        try
        {
            host.Body.Content = item.Id switch
            {
                "Volume" => new OverlayVolumeControl(_gameId),
                "Music" => new OverlayMusicControl(),
                "Browser" => new OverlayBrowserControl(),
                "Clock" => new OverlayTimeControl(false),
                "Timer" => new OverlayTimeControl(true),
                _ => throw new ArgumentOutOfRangeException(nameof(item))
            };
            if (host.Body.Content is OverlayMusicControl music)
            {
                music.OpenInBrowser += OpenSong;
                music.ExpandedChanged += expanded => ResizePlayer(item, host, expanded);
            }
            BindLock(item, host.Keep);
            host.PositionCommitted += () =>
            {
                if (item.CompactOffset.HasValue)
                    item.CompactOffset = new Vector(host.Left - _area.Left, host.Top - _area.Top);
                Remember(item);
            };
            host.KeyDown += OnKey;
            PlaceHost(item, host);
            item.Host = host;
            return host;
        }
        catch
        {
            (host.Body.Content as IDisposable)?.Dispose();
            host.EndSession();
            throw;
        }
    }

    private void CloseTool(Widget item)
    {
        if (item == _ballTool)
        {
            _ball?.CollapseToBall();
            if (_ball is not null) _ball.KeepBall.IsChecked = false;
            return;
        }
        if (item.Host is not { } host) return;
        if (item == _musicTool) _directPlayer = false;
        if (item == _browserTool) _songPageRequested = false;
        item.Host = null;
        item.CompactOffset = null;
        if (host.Body.Content is OverlayMusicControl music) music.OpenInBrowser -= OpenSong;
        (host.Body.Content as IDisposable)?.Dispose();
        host.EndSession();
    }

    private void ChangeSelection(Widget item)
    {
        if (_ending || _updating) return;
        if (!item.Enabled)
        {
            // × is an explicit close: save the final position before destroying its content.
            item.Locked = false;
            Remember(item);
            CloseTool(item);
        }
        ShowWidgets();
        if (!item.Enabled) return;
        Remember(item);
        if (item.Host is { IsVisible: true } host)
        {
            host.Activate();
            if (host.Body.Content is OverlayMusicControl music && !music.IsExpanded) music.MusicExpand.Focus();
            if (host.Body.Content is OverlayBrowserControl browser) browser.BrowserAddress.Focus();
        }
    }

    private void Enable(Widget item, bool lockIfHidden)
    {
        if (lockIfHidden && !_hubOpen) item.Locked = true;
        if (!item.Enabled) item.Button.IsChecked = true;
        else { ShowWidgets(); Remember(item); }
    }

    private void OpenSong(Uri address)
    {
        if (_ending || !address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps ||
            address.Host != "music.163.com" || !address.IsDefaultPort || address.UserInfo.Length != 0) return;
        _songPageRequested = true;
        Enable(_browserTool, lockIfHidden: true);
        if (_browserTool.Host is { } host && host.Body.Content is OverlayBrowserControl browser)
        {
            host.Activate();
            browser.OpenAddress(address);
        }
    }

    internal static bool ShouldShow(bool hub, bool enabled, bool pinned, bool foreground) =>
        foreground && enabled && (hub || pinned);

    private static void SetVisible(Window? window, bool show)
    {
        if (window is null || window.IsVisible == show) return;
        if (!show) { window.Hide(); return; }
        window.Show();
        // Animate only WPF content, not the native surface or the WebView2 child HWND.
        if (window is Base.WpfUiWindow && window.Content is Grid root &&
            SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast && !App.Settings.Prop.WPFSoftwareRender)
        {
            root.BeginAnimation(OpacityProperty, new DoubleAnimation(.80, 1, TimeSpan.FromMilliseconds(115))
            { FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    private void ShowWidgets()
    {
        if (_updating || _ending) return;
        _updating = true;
        try
        {
            foreach (var item in _widgets)
            {
                bool direct = item == _musicTool && _directPlayer;
                // Until the user actually opens the preview, even saved locks are dormant.
                // Only an explicit song selection may open a browser from the standalone player.
                bool canRestore = _gameId != 0 || _previewOpened || (item == _browserTool && _songPageRequested);
                bool visible = ShouldShow(_hubOpen || direct, item.Enabled, canRestore && item.Locked, _foreground);
                try
                {
                    if (item == _ballTool)
                    {
                        if (visible) GetBall().KeepBall.IsChecked = item.Locked;
                        SetVisible(_ball, visible);
                    }
                    else
                    {
                        if (visible) GetHost(item).Keep.IsChecked = item.Locked;
                        SetVisible(item.Host, visible);
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or System.Windows.Markup.XamlParseException)
                {
                    App.Logger.WriteException("Overlay::" + item.Id, ex);
                    item.Button.IsChecked = false;
                    item.Locked = false;
                    item.Button.ToolTip = Local("窗口打开失败，请重试。", "Unable to show this window. Try again.");
                }
            }
        }
        finally { _updating = false; }
    }

    // Save offsets relative to the game, not global desktop coordinates. The ball is
    // right-anchored so it stays on the right after moving to a different monitor.
    private void Remember(Widget item)
    {
        if (_ending) return;
        if (item == _ballTool && _ball is { } ball)
            _layout.Set(item.Id, new(item.Enabled, item.Locked, ball.BallOffset.X, ball.BallOffset.Y));
        else if (item.Host is { } host)
        {
            var offset = item.CompactOffset ?? new Vector(host.Left - _area.Left, host.Top - _area.Top);
            _layout.Set(item.Id, new(item.Enabled, item.Locked, offset.X, offset.Y));
        }
        else return;
        ScheduleSave();
    }
    private void RememberToolbar()
    {
        _layout.Set("Hub", new(true, false, Left - _area.Left, Top - _area.Top));
        ScheduleSave();
    }
    private void ScheduleSave()
    {
        _saveFailures = 0;
        _save.Stop();
        _save.Start();
    }
    private void FlushLayout()
    {
        _save.Stop();
        if (_layout.Save()) return;
        if (!_ending && ++_saveFailures <= 3) _save.Start();
        else App.Logger.WriteLine(nameof(GameOverlayWindow), "Overlay layout could not be saved.");
    }

    internal static Point Fit(Rect area, double left, double top, double width, double height) =>
        new(Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - height)));

    private Point DefaultPoint(Widget item) => item.Id switch
    {
        "Clock" => new(_area.Right - item.Size.Width - 18, _area.Top + 24),
        "Timer" => new(_area.Right - item.Size.Width - 18, _area.Bottom - item.Size.Height - 20),
        "Music" => new(_area.Left + 20, _area.Top + 76),
        "Volume" => new(_area.Left + 20, _area.Top + 270),
        _ => new(_area.Left + Math.Max(18, (_area.Width - item.Size.Width) / 2), _area.Top + 118)
    };
    // On a small or partly off-screen client, a library must still have room for a
    // searchable list, not just its title and transport bar. Other tools stay game-relative.
    internal static Rect PlayerArea(Rect game, Rect work, bool expanded) =>
        expanded && (game.Width < 470 || game.Height < 365) && !work.IsEmpty ? work : game;

    internal static Rect PlayerBounds(Rect area, Point anchor, bool expanded)
    {
        var desired = expanded ? MusicLibrary : MiniPlayer;
        var size = new Size(Math.Min(area.Width, desired.Width), Math.Min(area.Height, desired.Height));
        return new Rect(Fit(area, anchor.X, anchor.Y, size.Width, size.Height), size);
    }

    private void ResizePlayer(Widget item, OverlayWidgetWindow host, bool expanded)
    {
        if (_ending || host != item.Host) return;
        var current = new Vector(host.Left - _area.Left, host.Top - _area.Top);
        App.Logger.WriteLine("PlayerLayout", $"Mode={(expanded ? "Library" : "Mini")}, available={_area.Size}, previous={host.ActualWidth}x{host.ActualHeight}");
        if (expanded) item.CompactOffset = current;
        var available = PlayerArea(_area, _monitorArea, expanded);
        var rect = PlayerBounds(available, _area.TopLeft + (item.CompactOffset ?? current), expanded);
        host.Place(available, rect.TopLeft, rect.Size);
        // Commit both dimensions together before focus enters the newly visible view.
        if (host.IsLoaded) host.UpdateLayout();
        host.Dispatcher.InvokeAsync(() =>
        {
            if (host != item.Host || !host.IsVisible) return;
            var hwnd = new WindowInteropHelper(host).Handle;
            GetWindowRect(hwnd, out var native);
            App.Logger.WriteLine("PlayerLayout", $"Requested={rect.Size}, WPF={host.Width}x{host.Height}, actual={host.ActualWidth}x{host.ActualHeight}, HWND={native.Right-native.Left}x{native.Bottom-native.Top}, mode={host.SizeToContent}");
        }, DispatcherPriority.ContextIdle);
        if (!expanded) item.CompactOffset = null;
        Remember(item);
    }

    private void PlaceHost(Widget item, OverlayWidgetWindow host)
    {
        var point = _layout.Get(item.Id) is { } saved ? new Point(_area.Left + saved.X, _area.Top + saved.Y) : DefaultPoint(item);
        if (host.Body.Content is OverlayMusicControl music)
        {
            var available = PlayerArea(_area, _monitorArea, music.IsExpanded);
            var rect = PlayerBounds(available, point, music.IsExpanded);
            item.CompactOffset = music.IsExpanded ? point - _area.TopLeft : null;
            host.Place(available, rect.TopLeft, rect.Size);
            return;
        }
        host.Place(_area, point, new Size(item.Size.Width, Math.Min(item.Size.Height, Math.Max(100, _area.Height - 100))));
    }
    private void ArrangeArea(Rect area, bool reset = false)
    {
        _area = area;
        Width = Math.Min(ToolbarWidth - (_gameId == 0 ? 0 : 26), area.Width);
        Height = Math.Min(ToolbarHeight, area.Height);
        var saved = reset ? null : _layout.Get("Hub");
        var pos = Fit(area, area.Left + (saved?.X ?? (area.Width - Width) / 2), area.Top + (saved?.Y ?? 16), Width, Height);
        Left = pos.X;
        Top = pos.Y;
        if (reset) RememberToolbar();
        foreach (var item in _widgets)
        {
            if (item == _ballTool) continue;
            if (reset)
            {
                var point = DefaultPoint(item);
                _layout.Set(item.Id, new(item.Enabled, item.Locked, point.X - area.Left, point.Y - area.Top));
            }
            if (item.Host is { } host) PlaceHost(item, host);
        }
        _ball?.SetGameArea(area);
        if (reset)
        {
            _ball?.ResetBallPosition();
            _layout.Set("Ball", new(_ballTool.Enabled, _ballTool.Locked, 18, 172));
            ScheduleSave();
        }
    }

    private void ToggleHub() { if (_hubOpen) CollapseHub(); else OpenHub(); }
    private void OpenHub()
    {
        if (_ending) return;
        _directPlayer = false;
        _previewOpened = true;
        _hubOpen = true;
        SetVisible(this, true);
        ShowWidgets();
        Activate();
    }
    private void CollapseHub()
    {
        if (_ending || !_hubOpen) return;
        _hubOpen = false;
        SetVisible(this, false);
        ShowWidgets();
        if (_gameId == 0 || _gameWindow == IntPtr.Zero) return;
        GetWindowThreadProcessId(_gameWindow, out int pid);
        if (pid == _gameId) SetForegroundWindow(_gameWindow);
    }

    internal static bool AllowPanelKey(int game, int foreground, bool panel) => game > 0 && (foreground == game || panel);
    internal static Rect VisibleGameArea(Rect work, Rect client)
    {
        var visible = Rect.Intersect(work, client);
        return visible.Width >= 320 && visible.Height >= 180 ? visible : work;
    }

    private Rect GetGameArea(IntPtr hwnd)
    {
        if (_source?.CompositionTarget is not { } target) return SystemParameters.WorkArea;
        var bounds = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
        var scale = target.TransformFromDevice;
        var work = new Rect(scale.Transform(new Point(bounds.Left, bounds.Top)), scale.Transform(new Point(bounds.Right, bounds.Bottom)));
        _monitorArea = work;
        NativePoint origin = default;
        if (!GetClientRect(hwnd, out var client) || !ClientToScreen(hwnd, ref origin)) return work;
        var topLeft = scale.Transform(new Point(origin.X, origin.Y));
        var bottomRight = scale.Transform(new Point(origin.X + client.Right, origin.Y + client.Bottom));
        return VisibleGameArea(work, new Rect(topLeft, bottomRight));
    }
    private bool InForeground()
    {
        if (_source is null || _ending) return false;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out int pid);
        if (pid == _gameId)
        {
            _gameWindow = hwnd;
            var area = GetGameArea(hwnd);
            if (_area != area) ArrangeArea(area);
        }
        bool ours = pid == Environment.ProcessId && (hwnd == _source.Handle || _ball?.IsActive == true || _widgets.Any(w => w.Host?.IsActive == true));
        return AllowPanelKey(_gameId, pid, ours);
    }
    private void SyncHotkey(object? sender, EventArgs e)
    {
        if (_source is null || _ending) return;
        if (!InForeground())
        {
            if (_registered) UnregisterHotKey(_source.Handle, PanelKey);
            _registered = false;
            var hwnd = GetForegroundWindow();
            GetWindowThreadProcessId(hwnd, out int pid);
            if (_foreground && hwnd != IntPtr.Zero && pid != Environment.ProcessId)
            {
                _foreground = _hubOpen = false;
                SetVisible(this, false);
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
        ToggleHub();
        return IntPtr.Zero;
    }
    private void OnKey(object sender, KeyEventArgs e)
    {
        OnPreviewShortcut(sender, e);
        if (e.Handled || e.Key != Key.Escape || !_hubOpen) return;
        e.Handled = true;
        CollapseHub();
    }
    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (_ending || _dragging || e.LeftButton != MouseButtonState.Pressed) return;
        e.Handled = true;
        _dragging = true;
        try { DragMove(); }
        catch (InvalidOperationException) { return; }
        finally { _dragging = false; if (_ending && IsLoaded) Close(); }
        if (_ending) return;
        var point = Fit(_area, Left, Top, Width, Height);
        Left = point.X; Top = point.Y;
        RememberToolbar();
    }
    private void Hide_Click(object sender, RoutedEventArgs e) => CollapseHub();
    private void Dismiss_Click(object sender, RoutedEventArgs e) { if (_gameId == 0) EndSession(); else CollapseHub(); }
    private void ResetLayout_Click(object sender, RoutedEventArgs e) => ArrangeArea(_area, true);
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_gameId > 0 && !_ending)
        {
            e.Cancel = true;
            Dispatcher.InvokeAsync(CollapseHub);
        }
        base.OnClosing(e);
    }
    internal void EndSession()
    {
        if (_ending) return;
        _ending = true;
        if (!_dragging) Close();
    }
    protected override void OnClosed(EventArgs e)
    {
        _ending = true;
        _focus.Stop();
        _minute.Stop();
        FlushLayout();
        if (_source is { IsDisposed: false })
        {
            if (_registered) UnregisterHotKey(_source.Handle, PanelKey);
            _source.RemoveHook(HandleMessage);
        }
        _source = null;
        foreach (var item in _widgets) if (item.Host is not null) CloseTool(item);
        _ball?.Close();
        base.OnClosed(e);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
