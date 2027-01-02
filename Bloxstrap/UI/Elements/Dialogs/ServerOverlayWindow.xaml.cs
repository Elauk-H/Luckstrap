using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

using Bloxstrap.Integrations;
using Bloxstrap.Models.Entities;

namespace Bloxstrap.UI.Elements.Dialogs
{
    public partial class ServerOverlayWindow : Window
    {
        private const int HotkeyId = 1;
        private const int HotkeyMessage = 0x0312;
        private const uint ControlShiftNoRepeat = 0x4006;
        private const uint KeyL = 0x4C;
        private bool _dragged;
        private Point? _dragStart;
        private Rect _gameArea;
        // 保留球相对游戏右上角的偏移，展开面板时的边界修正不改变它。
        // Keep the initial right-hand lane below the clock (24 + 128), with a 20 DIP gap.
        private static readonly Vector DefaultBallOffset = new(18, 172);
        private Vector _ballOffset = DefaultBallOffset;
        private Action? _removeBall;
        internal event Action? ToggleRequested;
        internal event Action? PositionCommitted;

        internal void AttachHub(Action remove, Func<bool> inForeground)
        {
            _removeBall = remove;
            _hubInForeground = inForeground;
            string hint = Local("锁定后，收起主控仍会显示性能球", "Keep the performance ball visible when the toolbar is hidden");
            KeepBall.ToolTip = hint;
            System.Windows.Automation.AutomationProperties.SetName(KeepBall, hint);
            KeepBall.Visibility = RemoveBall.Visibility = Visibility.Visible;
            DismissOverlay.Visibility = Visibility.Collapsed;
        }

        internal Vector BallOffset
        {
            get => _ballOffset;
            set
            {
                _ballOffset = new Vector(
                    double.IsFinite(value.X) ? Math.Max(0, value.X) : DefaultBallOffset.X,
                    double.IsFinite(value.Y) ? Math.Max(0, value.Y) : DefaultBallOffset.Y);
                PositionWindow();
            }
        }

        private void BallDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _dragged = false;
            _dragStart = e.GetPosition(this);
        }

        private void BallMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_dragStart is not Point start || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || !LatencyBall.IsMouseCaptured) return;
            Vector delta = e.GetPosition(this) - start;
            if (!_dragged && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragged = true;
            Left = Math.Clamp(Left + delta.X, _gameArea.Left, Math.Max(_gameArea.Left, _gameArea.Right - ActualWidth));
            Top = Math.Clamp(Top + delta.Y, _gameArea.Top, Math.Max(_gameArea.Top, _gameArea.Bottom - ActualHeight));
            _ballOffset = new Vector(Math.Max(0, _gameArea.Right - Left - ActualWidth), Math.Max(0, Top - _gameArea.Top));
        }

        private void BallUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _dragStart = null;
            if (!_dragged) return;
            e.Handled = true;
            LatencyBall.ReleaseMouseCapture();
        }

        private void BallLostCapture(object sender, System.Windows.Input.MouseEventArgs e)
        {
            // 正常松手和中途切换窗口都在此结束拖动；普通点击仍交给按钮处理。
            _dragStart = null;
            if (!_dragged) return;
            _dragged = false;
            if (!_closed) PositionCommitted?.Invoke();
        }

        private readonly ActivityWatcher? _watcher;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
        private HwndSource? _source;
        private Func<bool>? _hubInForeground;
        private DispatcherTimer? _standaloneFocus;
        private BallHotkey? _hotkey;
        private bool _measuring;
        private bool _closed;
        private bool _expanded;
        private ActivityData? _regionActivity;
        private string? _region;

        private readonly int _processId;
        private bool _readingVolume;

        private readonly DispatcherTimer _fpsTimer = new() { Interval = TimeSpan.FromSeconds(1) };
        private GameFrameRate? _frames;
        private long? _lastPing;
        private int _lastVolume = 60;
        private bool _syncControls, _saving, _rejoining;
        private int? _pendingCap;
        private FastFlagProfile? _pendingProfile;
        private Dictionary<string, object> _flags = new();
        private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;
        private readonly bool _preview;
        private static ServerOverlayWindow? _openPreview;

        public static void ShowPreview(Window? owner)
        {
            if (owner is null) return;
            if (_openPreview is { } existing) { existing.Close(); return; }
            var preview = new ServerOverlayWindow(expanded: true) { Owner = owner };
            preview.Closed += (_, _) => _openPreview = null;
            preview.Show();
            _openPreview = preview;
        }

        internal static ServerOverlayWindow CreateBallPreview() => new(expanded: false);

        // 预览不连接活动监视器、游戏音量或全局快捷键。
        private ServerOverlayWindow(bool expanded)
        {
            _preview = true;
            InitializeComponent();
            Title = Strings.Home_PreviewOverlay;
            PanelHeading.Text = Strings.Overlay_Demo;
            CollapseButton.ToolTip = Strings.Overlay_Collapse;
            System.Windows.Automation.AutomationProperties.SetName(CollapseButton, Strings.Overlay_Collapse);
            SourceText.Text = Strings.Overlay_DemoNote;
            ShortcutNote.Visibility = Visibility.Collapsed;
            RejoinButton.Content = Strings.ContextMenu_GameHistory_Rejoin;
            RejoinButton.IsEnabled = false;
            OverlayMain.Content = Strings.Common_Close;
            InitializeControls();
            BallValue.Text = "120";
            FpsText.Text = "120 FPS";
            FrameHint.Visibility = Visibility.Collapsed;
            LatencyBall.ToolTip = Strings.Overlay_Demo;
            System.Windows.Automation.AutomationProperties.SetName(LatencyBall, Strings.Overlay_Demo);
            ConnectionText.Text = Strings.Overlay_NotConnected;
            LatencyText.Text = String.Format(Strings.Overlay_Latency, "28 ms");
            RegionText.Text = String.Format(Strings.Overlay_Region, Strings.Overlay_Unavailable);
            GameVolume.IsEnabled = true;
            System.Windows.Automation.AutomationProperties.SetName(GameVolume, Strings.Overlay_Volume);
            GameVolume.Value = 64;
            SetExpanded(expanded);
        }

        private void InitializeControls()
        {
            SetGameArea(SystemParameters.WorkArea);
            SizeChanged += (_, _) => PositionWindow();
            PreviewKeyDown += (_, args) =>
            {
                if (_removeBall is not null && args.SystemKey == System.Windows.Input.Key.F4)
                {
                    args.Handled = true;
                    Dismiss_Click(this, args);
                    return;
                }
                if (args.Key != System.Windows.Input.Key.Escape || OverlayProfile.IsDropDownOpen) return;
                if (_preview && _removeBall is null) Close();
                else if (_expanded) TogglePanel_Click(this, args);
                else return;
                args.Handled = true;
            };
            ProfileTitle.Text = Local("快速旗帜 · 性能方案", "FastFlags · Performance profile");
            OpacityTitle.Text = Local("悬浮窗不透明度", "Overlay opacity");
            CapDefault.Content = Local("默认", "Default");
            CapDefault.ToolTip = Local("移除自定义上限，使用 Roblox 默认设置", "Remove the cap override and use the Roblox default");
            MuteButton.Content = Local("静音", "Mute");
            Opacity90.IsChecked = true;
            System.Windows.Automation.AutomationProperties.SetName(OverlayProfile, ProfileTitle.Text);
            _syncControls = true;
            OverlayProfile.ItemsSource = FastFlagProfileDefaults.GetBuiltinProfiles();
            _syncControls = false;
            LoadPreferences();
        }

        private void LoadPreferences()
        {
            if (_saving || _pendingProfile is not null || _pendingCap.HasValue) return;
            try
            {
                var flags = _preview ? new Dictionary<string,object> { [FastFlagManager.PresetFlags["Rendering.Framerate"]] = "120" }
                                     : OverlayPreferences.Read(App.FastFlags.FileLocation);
                ShowPreferences(flags);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                OverlayProfile.IsEnabled = CapChoices.IsEnabled = OverlayApply.IsEnabled = false;
                ProfileNote.Text = Local("配置读取失败，未修改文件。请检查后重新展开。", "Could not read settings. Check the file and reopen the panel.");
            }
        }

        private void ShowPreferences(Dictionary<string,object> flags)
        {
            _flags = flags;
            _pendingProfile = null;
            _pendingCap = null;
            _syncControls = true;
            var match = FastFlagProfileDefaults.MatchBuiltin(flags);
            OverlayProfile.SelectedItem = OverlayProfile.Items.Cast<FastFlagProfile>().FirstOrDefault(p => p.Name == match?.Name);
            ShowCap(OverlayPreferences.ReadCap(flags) ?? 0);
            _syncControls = false;
            bool enabled = _preview || App.Settings.Prop.UseFastFlagManager;
            OverlayProfile.IsEnabled = CapChoices.IsEnabled = enabled;
            OverlayApply.IsEnabled = false;
            ProfileNote.Text = _preview ? Local("仅预览，不写入配置。", "Preview only. No changes are saved.") : !enabled ? Strings.Shell_ManagerOff :
                (match is null ? Strings.Perf_CustomCurrent + " · " : "") + Local("保存后重新启动游戏；部分参数可能被 Roblox 忽略。", "Restart the game after saving. Roblox may ignore some flags.");
        }

        private void ShowCap(int cap)
        {
            CapValue.Text = cap == 0 ? Strings.Perf_Tags_FPS_Default : $"{cap} FPS";
            foreach (var button in CapChoices.Children.OfType<System.Windows.Controls.RadioButton>())
                button.IsChecked = (string)button.Tag == cap.ToString(CultureInfo.InvariantCulture);
        }

        private void CapChanged(object sender, RoutedEventArgs e)
        {
            if (_syncControls || sender is not FrameworkElement { Tag: string value } || !int.TryParse(value, out int cap)) return;
            _pendingCap = cap;
            CapValue.Text = cap == 0 ? Strings.Perf_Tags_FPS_Default : $"{cap} FPS";
            MarkPending();
        }

        private void ProfileChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_syncControls || OverlayProfile.SelectedItem is not FastFlagProfile profile) return;
            _pendingProfile = profile;
            _pendingCap = null;
            _syncControls = true;
            ShowCap(OverlayPreferences.ReadCap(FastFlagProfileDefaults.BuildFlags(profile, _flags, false)) ?? 0);
            _syncControls = false;
            MarkPending();
        }

        private void MarkPending()
        {
            if (_preview) return;
            ProfileNote.Text = Local("尚未保存。保存后重启游戏，部分参数可能被忽略。", "Unsaved. Restart after saving. Some flags may be ignored.");
            OverlayApply.IsEnabled = App.Settings.Prop.UseFastFlagManager && !_saving;
        }

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (_preview || _saving || !App.Settings.Prop.UseFastFlagManager || !_expanded) return;
            _saving = true;
            OverlayApply.IsEnabled = OverlayProfile.IsEnabled = CapChoices.IsEnabled = RejoinButton.IsEnabled = false;
            var profile = _pendingProfile;
            int? cap = _pendingCap;
            try
            {
                var saved = await Task.Run(() => OverlayPreferences.Save(App.FastFlags.FileLocation, profile, cap));
                if (_closed) return;
                ShowPreferences(saved);
                ProfileNote.Text = Local("已保存。重启游戏后读取，Roblox 可能忽略部分参数。", "Saved. Restart Roblox to load. Some flags may be ignored.");
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(nameof(ServerOverlayWindow), $"Overlay save failed: {ex.GetType().Name}");
                ProfileNote.Text = Local("未保存。请检查文件格式或占用情况后重试。", "Not saved. Check file format or access and try again.");
                OverlayApply.IsEnabled = OverlayProfile.IsEnabled = CapChoices.IsEnabled = true;
            }
            finally { _saving = false; if (!_closed) Refresh(); }
        }

        private void OpacityChanged(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: string value } && int.TryParse(value, out int pct))
                Opacity = Math.Clamp(pct / 100d, .78, 1);
        }

        private void Mute_Click(object sender, RoutedEventArgs e)
        {
            if (!GameVolume.IsEnabled) return;
            if (GameVolume.Value > 0) { _lastVolume = Math.Max(1, (int)Math.Round(GameVolume.Value)); GameVolume.Value = 0; }
            else GameVolume.Value = _lastVolume;
        }

        private void Dismiss_Click(object sender, RoutedEventArgs e)
        {
            if (_closed) return;
            if (_removeBall is { } remove)
            {
                SetExpanded(false);
                remove();
            }
            else if (_preview) Close();
            else TogglePanel_Click(sender, e);
        }

        public ServerOverlayWindow(ActivityWatcher? watcher, int processId)
        {
            _watcher = watcher;
            _processId = processId;
            InitializeComponent();

            InitializeControls();
            PanelHeading.Text = App.ProjectName;
            _fpsTimer.Tick += (_, _) => UpdateFrameDisplay();
            CollapseButton.ToolTip = Strings.Overlay_Collapse;
            System.Windows.Automation.AutomationProperties.SetName(CollapseButton, Strings.Overlay_Collapse);
            DismissOverlay.Visibility = Visibility.Collapsed;
            SourceText.Text = watcher is null
                ? Local("活动跟踪已关闭，无法查看服务器信息或重新加入。", "Activity tracking is off. Server details and rejoining are unavailable.")
                : Strings.Overlay_Source;
            RejoinButton.Content = Strings.ContextMenu_GameHistory_Rejoin;
            _timer.Tick += (_, _) => Refresh();
            if (_watcher is not null)
            {
                _watcher.OnGameJoin += GameChanged;
                _watcher.OnGameLeave += GameChanged;
            }
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible && !_closed)
                {
                    _frames ??= new GameFrameRate(_processId);
                    _fpsTimer.Start();
                    if (_expanded) LoadPreferences();
                    Render(_watcher?.InGame == true, null);
                    Refresh();
                    _timer.Start();
                }
                else StopMonitoring();
            };
            Render(false, null);
        }

        internal sealed class BallHotkey(Func<bool> register, Action release)
        {
            private bool _registered, _foreground, _hiddenByUser;
            private long _retryAt;
            internal bool StandaloneVisible => _foreground && !_hiddenByUser;

            internal void Deactivate()
            {
                _foreground = false;
                if (_registered) release();
                _registered = false;
            }

            internal void Sync(bool foreground, long now)
            {
                if (!foreground) { Deactivate(); return; }
                _foreground = true;
                if (_registered || now < _retryAt) return;
                _registered = register();
                if (!_registered) _retryAt = now + 5000;
            }

            internal bool TryToggle(bool foreground, Action? toggleHubBall)
            {
                if (!foreground) Deactivate();
                if (!_registered) return false;
                if (toggleHubBall is not null) toggleHubBall();
                else _hiddenByUser = !_hiddenByUser;
                return true;
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (_preview || _closed) return;
            // 主控只调用 EnsureHandle，此时窗口可能尚未挂接到可视树。
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || HwndSource.FromHwnd(hwnd) is not { IsDisposed: false } source) return;
            _source = source;
            source.AddHook(HandleMessage);
            bool warned = false;
            _hotkey = new BallHotkey(() =>
            {
                bool registered = RegisterHotKey(hwnd, HotkeyId, ControlShiftNoRepeat, KeyL);
                if (!registered && !warned)
                {
                    warned = true;
                    App.Logger.WriteLine(nameof(ServerOverlayWindow), "Could not register Ctrl+Shift+L for the server overlay");
                }
                return registered;
            }, () =>
            {
                if (!source.IsDisposed && source.Handle == hwnd) UnregisterHotKey(hwnd, HotkeyId);
            });
            if (_hubInForeground is not null) return;

            // 采样会随窗口隐藏而停止，焦点检查必须独立运行，才能在切回游戏时恢复。
            _standaloneFocus = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _standaloneFocus.Tick += SyncStandalone;
            _standaloneFocus.Start();
            // 等启动方的首次 Show 完成再决定是否隐藏，避免在初始化中重入 Show。
            Dispatcher.InvokeAsync(() => SyncStandalone(null, EventArgs.Empty), DispatcherPriority.Loaded);
        }

        private bool InForeground()
        {
            if (_hubInForeground is { } check) return check();
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out int pid) == 0) return false;
            return GameOverlayWindow.AllowPanelKey(_processId, pid, pid == Environment.ProcessId && hwnd == _source?.Handle);
        }

        internal void SyncHotkey(bool foreground)
        {
            if (_closed || _source is not { IsDisposed: false } || _source.Handle == IntPtr.Zero) return;
            _hotkey?.Sync(foreground, Environment.TickCount64);
        }

        private void SyncStandalone(object? sender, EventArgs e)
        {
            if (_closed || _source is not { IsDisposed: false } || _source.Handle == IntPtr.Zero || _hotkey is null) return;
            SyncHotkey(InForeground());
            if (IsVisible == _hotkey.StandaloneVisible) return;
            if (IsVisible) Hide();
            else Show();
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            _fpsTimer.Stop();
            if (_preview) { base.OnClosed(e); return; }
            StopMonitoring();
            if (_watcher is not null)
            {
                _watcher.OnGameJoin -= GameChanged;
                _watcher.OnGameLeave -= GameChanged;
            }

            if (_standaloneFocus is not null)
            {
                _standaloneFocus.Stop();
                _standaloneFocus.Tick -= SyncStandalone;
            }
            _hotkey?.Deactivate();
            _hotkey = null;
            if (_source is { IsDisposed: false }) _source.RemoveHook(HandleMessage);
            _source = null;

            base.OnClosed(e);
        }

        private void StopMonitoring()
        {
            _timer.Stop();
            _fpsTimer.Stop();
            var source = _frames;
            _frames = null;
            if (source is not null) _ = Task.Run(source.Dispose);
        }

        private void UpdateFrameDisplay()
        {
            if (_preview || _closed) return;
            int? fps = _frames?.ReadFps();
            bool fallback = !fps.HasValue && _lastPing.HasValue;
            BallValue.Text = fps?.ToString() ?? _lastPing?.ToString() ?? "—";
            BallUnit.Text = fallback ? "ms" : "FPS";
            FpsText.Text = fps.HasValue ? $"{fps} FPS" : "— FPS";
            FrameHint.Text = _frames?.Unavailable == true
                ? Local("系统未提供游戏帧率。", "Game FPS unavailable from Windows.")
                : Local("游戏提交帧率 · DXGI", "Game presentation rate · DXGI");
            string summary = $"{FpsText.Text}\n{LatencyText.Text}\n{RegionText.Text}";
            LatencyBall.ToolTip = summary;
            System.Windows.Automation.AutomationProperties.SetName(LatencyBall, summary);
        }

        // 区域采用 WPF 屏幕坐标（DIP），副屏的原点可以为负。
        internal void CollapseToBall()
        {
            if (!_closed && _expanded) SetExpanded(false);
        }

        internal void ResetBallPosition()
        {
            _ballOffset = DefaultBallOffset;
            PositionWindow();
        }

        internal void SetGameArea(Rect area)
        {
            if (area.IsEmpty || area.Width <= 0 || area.Height <= 0 ||
                !double.IsFinite(area.Left) || !double.IsFinite(area.Top) ||
                !double.IsFinite(area.Right) || !double.IsFinite(area.Bottom))
                area = SystemParameters.WorkArea;
            if (_gameArea == area) return;
            _gameArea = area;
            DetailsPanel.MaxHeight = Math.Max(0, area.Height - 24);
            DetailsPanel.MaxWidth = Math.Max(0, area.Width - 24);
            PositionWindow();
        }

        private void PositionWindow()
        {
            if (_closed) return;
            double right = Math.Max(_gameArea.Left, _gameArea.Right - ActualWidth);
            double bottom = Math.Max(_gameArea.Top, _gameArea.Bottom - ActualHeight);
            Left = Math.Clamp(right - _ballOffset.X, _gameArea.Left, right);
            Top = Math.Clamp(_gameArea.Top + _ballOffset.Y, _gameArea.Top, bottom);
        }

        private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != HotkeyMessage || wParam.ToInt64() != HotkeyId || _closed || !IsEnabled ||
                _source is not { IsDisposed: false } || hwnd == IntPtr.Zero || hwnd != _source.Handle || _hotkey is null)
                return IntPtr.Zero;

            // 切换前台后，旧的 WM_HOTKEY 仍可能排在定时器之前。
            handled = _hotkey.TryToggle(InForeground(), ToggleRequested);
            if (_hubInForeground is null) SyncStandalone(null, EventArgs.Empty);

            return IntPtr.Zero;
        }

        private void SetExpanded(bool expanded)
        {
            _expanded = expanded;
            DetailsPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            LatencyBall.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        }

        private void TogglePanel_Click(object sender, RoutedEventArgs e)
        {
            SetExpanded(!_expanded);
            if (_expanded)
            {
                if (!_preview) LoadPreferences();
                PanelScroll.ScrollToTop();
            }
            else if (!_preview && IsActive)
            {
                try
                {
                    using var game = Process.GetProcessById(_processId);
                    if (game.MainWindowHandle != IntPtr.Zero) SetForegroundWindow(game.MainWindowHandle);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            Refresh();
        }

        private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (MuteButton is not null) MuteButton.Content = e.NewValue == 0 ? Local("恢复", "Unmute") : Local("静音", "Mute");
            if (_preview) { if (VolumeText is not null) VolumeText.Text = Strings.Overlay_Volume + $": {e.NewValue:0}%"; return; }
            if (!_readingVolume && _expanded && GameVolume.IsEnabled)
                UpdateVolume((float)(e.NewValue / 100));
        }

        private void UpdateVolume(float? requested)
        {
            // 音量按游戏进程读取，不依赖活动跟踪提供服务器信息。
            float? value = !_preview && !_closed && IsVisible && (_watcher is null || _watcher.InGame)
                ? global::Bloxstrap.Utility.GameSessionVolume.Access(_processId, requested) : null;
            _readingVolume = true;
            try
            {
                MuteButton.IsEnabled = GameVolume.IsEnabled = value.HasValue;
                MuteButton.Content = value == 0 ? Local("恢复", "Unmute") : Local("静音", "Mute");
                if (value.HasValue)
                    GameVolume.Value = Math.Round(value.Value * 100);
                VolumeText.Text = Strings.Overlay_Volume + ": " + (value.HasValue ? $"{GameVolume.Value:0}%" : Strings.Overlay_Unavailable);
                System.Windows.Automation.AutomationProperties.SetName(GameVolume, Strings.Overlay_Volume);
            }
            finally { _readingVolume = false; }
        }

        private void OpenMain_Click(object sender, RoutedEventArgs e)
        {
            if (_preview) { Dismiss_Click(sender, e); return; }
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Paths.Process,
                    Arguments = "-menu",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(nameof(ServerOverlayWindow), ex);
            }
        }

        internal static ProcessStartInfo? RejoinStart(string launcher, ActivityData game)
        {
            bool isPrivate = game.ServerType == ServerType.Private;
            string key = isPrivate ? game.AccessCode : game.JobId;
            if (game.PlaceId <= 0 || String.IsNullOrWhiteSpace(key)) return null;
            var info = new ProcessStartInfo(launcher) { UseShellExecute = false };
            string parameter = isPrivate ? "accessCode" : "gameInstanceId";
            info.ArgumentList.Add($"roblox://experiences/start?placeId={game.PlaceId.ToString(CultureInfo.InvariantCulture)}&{parameter}={Uri.EscapeDataString(key)}");
            return info;
        }

        private async void Rejoin_Click(object sender, RoutedEventArgs e)
        {
            if (_preview || _watcher is null || _saving || _rejoining || !_expanded) return;
            var activity = _watcher.Data;
            if (!IsCurrentActivity(activity) || RejoinStart(Paths.Process, activity) is not { } request) return;
            _rejoining = true;
            RejoinButton.IsEnabled = false;
            try
            {
                string warning = _pendingCap.HasValue || _pendingProfile is not null
                    ? Local("未保存的方案不会生效。", "Unsaved changes will not be applied. ") : "";
                warning += Local("是否重新加入当前服务器？可能丢失对局进度。若沿用当前进程，新设置需退出游戏再启动。",
                    "Rejoin this server? Progress may be lost. If Roblox reuses this session, restart the game to load new settings.");
                if (MessageBox.Show(this, warning, Strings.Overlay_Title, MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !_expanded ||
                    !IsCurrentActivity(activity) || RejoinStart(Paths.Process, activity)?.ArgumentList[0] != request.ArgumentList[0]) return;
                using var launched = Process.Start(request) ?? throw new InvalidOperationException(Strings.Overlay_Unavailable);
                await Task.Delay(3000);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(nameof(ServerOverlayWindow), $"Rejoin: {ex.GetType().Name}");
                if (!_closed) MessageBox.Show(this, ex.Message, Strings.Overlay_Title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { _rejoining = false; if (!_closed) Refresh(); }
        }

        private void GameChanged(object? sender, EventArgs e)
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (!_closed && IsVisible)
                {
                    Render(_watcher?.InGame == true, null);
                    Refresh();
                }
            });
        }

        private async void Refresh()
        {
            if (_preview) return;
            if (_closed || !IsVisible)
                return;

            if (_expanded)
                UpdateVolume(null);
            if (_watcher is not { InGame: true })
            {
                RejoinButton.IsEnabled = false;
                _regionActivity = null;
                _region = null;
                Render(false, null);
                return;
            }

            ActivityData activity = _watcher.Data;
            RejoinButton.IsEnabled = !_rejoining && !_saving && IsCurrentActivity(activity) && RejoinStart(Paths.Process, activity) is not null;
            if (_expanded && App.Settings.Prop.ShowServerDetails && !ReferenceEquals(_regionActivity, activity))
            {
                _regionActivity = activity;
                _region = null;
                _ = RefreshRegionAsync(activity);
            }

            if (!activity.MachineAddressValid || !IPAddress.TryParse(activity.MachineAddress, out IPAddress? address))
            {
                Render(true, null);
                return;
            }

            if (_measuring)
                return;

            _measuring = true;
            long? milliseconds = null;
            try
            {
                using var ping = new Ping();
                PingReply reply = await ping.SendPingAsync(address, 1200);
                if (reply.Status == IPStatus.Success)
                    milliseconds = reply.RoundtripTime;
            }
            catch (PingException)
            {
                // Some server endpoints or local network policies block ICMP.
            }
            finally
            {
                _measuring = false;
            }

            if (IsCurrentActivity(activity))
                Render(true, milliseconds);
        }

        private async Task RefreshRegionAsync(ActivityData activity)
        {
            string? region = await activity.QueryServerLocation();
            if (!ReferenceEquals(_regionActivity, activity))
                return;

            _region = region;
            if (IsCurrentActivity(activity))
                RenderRegion();
        }

        private bool IsCurrentActivity(ActivityData activity) =>
            !_closed && IsVisible && _watcher is { InGame: true } && ReferenceEquals(_watcher.Data, activity);

        private void Render(bool connected, long? milliseconds)
        {
            _lastPing = connected ? milliseconds : null;
            ConnectionText.Text = _watcher is null ? Strings.Overlay_Unavailable
                : connected ? Strings.Overlay_Connected : Strings.Overlay_NotConnected;
            LatencyText.Text = string.Format(CultureInfo.CurrentCulture, Strings.Overlay_Latency,
                _lastPing.HasValue ? $"{_lastPing} ms" : Strings.Overlay_Unavailable);
            RenderRegion();
            UpdateFrameDisplay();
        }

        private void RenderRegion()
        {
            string? region = _watcher is { InGame: true } && ReferenceEquals(_regionActivity, _watcher.Data) && App.Settings.Prop.ShowServerDetails
                ? _region
                : null;
            RegionText.Text = string.Format(CultureInfo.CurrentCulture, Strings.Overlay_Region, region ?? Strings.Overlay_Unavailable);
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
