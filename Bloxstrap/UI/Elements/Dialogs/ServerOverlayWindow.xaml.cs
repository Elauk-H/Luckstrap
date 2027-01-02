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
        private const int PanelKeyId = 2;
        private const uint TildeKey = 0xC0; // VK_OEM_3 (the key below Esc on US layouts)
        private const uint ShiftNoRepeat = 0x4004;
        private readonly DispatcherTimer _foreground = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private readonly Stopwatch _stopwatch = new();
        private bool _panelKeyRegistered, _dragged;
        private Point? _dragStart, _anchor;
        private IntPtr _lastGameWindow;
        private long _nextRegistration;

        internal static bool AllowPanelKey(int game, int foreground, bool panel) =>
            game > 0 && (foreground == game || panel);

        private bool CanUsePanelKey()
        {
            if (_closed || _preview || _source is null || !IsEnabled) return false;
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == _processId) _lastGameWindow = hwnd;
            return AllowPanelKey(_processId, (int)pid, hwnd == _source.Handle);
        }

        private void SyncPanelKey()
        {
            if (_source is null || _closed) return;
            bool enabled = CanUsePanelKey();
            if (!enabled && _panelKeyRegistered)
            {
                UnregisterHotKey(_source.Handle, PanelKeyId);
                _panelKeyRegistered = false;
            }
            if (!enabled || _panelKeyRegistered || Environment.TickCount64 < _nextRegistration) return;
            _panelKeyRegistered = RegisterHotKey(_source.Handle, PanelKeyId, ShiftNoRepeat, TildeKey);
            _nextRegistration = _panelKeyRegistered ? 0 : Environment.TickCount64 + 5000;
            ShortcutNote.Text = _panelKeyRegistered ? Strings.Overlay_HotkeyHint :
                Local("Shift + ~ 已被占用，请点击悬浮球。", "Shift + ~ is busy. Click the floating button.");
            if (!_hotkeyRegistered && _panelKeyRegistered)
                ShortcutNote.Text = Local("Shift + ~ 展开或收起面板", "Shift + ~ to expand or collapse");
        }

        private void SelectTab(object sender, RoutedEventArgs e)
        {
            bool tools = sender == ToolsTab;
            ToolsTab.Tag = tools ? "active" : null;
            GameTab.Tag = tools ? null : "active";
            ToolsPanel.Visibility = tools ? Visibility.Visible : Visibility.Collapsed;
            GamePanel.Visibility = tools ? Visibility.Collapsed : Visibility.Visible;
            PanelScroll.ScrollToTop();
            RefreshTime();
        }

        private void RefreshTime()
        {
            var now = DateTime.Now;
            OverlayClock.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            OverlayDate.Text = now.ToString(Local("M月d日 dddd", "dddd, MMMM d"), CultureInfo.CurrentUICulture);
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
            var work = SystemParameters.WorkArea;
            Left = Math.Clamp(Left + delta.X, work.Left, Math.Max(work.Left, work.Right - ActualWidth));
            Top = Math.Clamp(Top + delta.Y, work.Top, Math.Max(work.Top, work.Bottom - ActualHeight));
            _anchor = new Point(Left + ActualWidth, Top);
        }

        private void BallUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _dragStart = null;
            if (!_dragged) return;
            LatencyBall.ReleaseMouseCapture();
            _dragged = false;
            e.Handled = true;
        }

        private readonly ActivityWatcher _watcher;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
        private HwndSource? _source;
        private bool _hotkeyRegistered;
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
            var preview = new ServerOverlayWindow { Owner = owner };
            preview.Closed += (_, _) => _openPreview = null;
            preview.Show();
            _openPreview = preview;
        }

        // Do not attach to the watcher, game audio or global shortcuts in preview mode.
        private ServerOverlayWindow()
        {
            _preview = true;
            _watcher = null!;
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
            _expanded = true;
            DetailsPanel.Visibility = Visibility.Visible;
            LatencyBall.Visibility = Visibility.Collapsed;
            SizeChanged += (_, _) => PositionWindow();
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        }

        private void InitializeControls()
        {
            DetailsPanel.MaxHeight = Math.Max(220, SystemParameters.WorkArea.Height - 50);
            DetailsPanel.MaxWidth = Math.Max(240, SystemParameters.WorkArea.Width - 24);
            GameTab.Content = Local("游戏", "Game");
            ToolsTab.Content = Local("音乐与时间", "Music & time");
            TimerTitle.Text = Local("秒表", "Stopwatch");
            TimerReset.Content = Local("重置", "Reset");
            ToolsHint.Text = Local("收起面板后继续播放和计时。关闭窗口后清空队列。", "Playback and the stopwatch continue when collapsed. Closing clears the queue.");
            RefreshTime();
            _fpsTimer.Tick += (_, _) => { if (_expanded && ToolsPanel.IsVisible) RefreshTime(); };
            if (_preview) _fpsTimer.Start();
            else KeyDown += (_, args) =>
            {
                if (args.Key != System.Windows.Input.Key.Escape || !_expanded || OverlayProfile.IsDropDownOpen) return;
                TogglePanel_Click(this, args);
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
            if (_preview) Close();
            else TogglePanel_Click(sender,e);
        }

        public ServerOverlayWindow(ActivityWatcher watcher, int processId)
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
            SourceText.Text = Strings.Overlay_Source;
            RejoinButton.Content = Strings.ContextMenu_GameHistory_Rejoin;
            SizeChanged += (_, _) => PositionWindow();
            _timer.Tick += (_, _) => Refresh();
            _watcher.OnGameJoin += GameChanged;
            _watcher.OnGameLeave += GameChanged;
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible && !_closed)
                {
                    _frames ??= new GameFrameRate(_processId);
                    _fpsTimer.Start();
                    if (_expanded) LoadPreferences();
                    Render(_watcher.InGame, null);
                    Refresh();
                    _timer.Start();
                }
                else StopMonitoring();
            };
            Render(false, null);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (_preview) return;
            _source = PresentationSource.FromVisual(this) as HwndSource;
            if (_source is null)
                return;

            _source.AddHook(HandleMessage);
            _foreground.Tick += (_, _) => SyncPanelKey();
            _foreground.Start();
            _hotkeyRegistered = RegisterHotKey(_source.Handle, HotkeyId, ControlShiftNoRepeat, KeyL);
            if (!_hotkeyRegistered)
                App.Logger.WriteLine(nameof(ServerOverlayWindow), "Could not register Ctrl+Shift+L for the server overlay");
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            _foreground.Stop();
            _fpsTimer.Stop();
            _stopwatch.Stop();
            Music.Dispose();
            if (_preview) { base.OnClosed(e); return; }
            StopMonitoring();
            _watcher.OnGameJoin -= GameChanged;
            _watcher.OnGameLeave -= GameChanged;

            if (_source is not null)
            {
                if (_hotkeyRegistered)
                    UnregisterHotKey(_source.Handle, HotkeyId);
                if (_panelKeyRegistered) UnregisterHotKey(_source.Handle, PanelKeyId);
                _source.RemoveHook(HandleMessage);
            }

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

        private void PositionWindow()
        {
            Rect workArea = SystemParameters.WorkArea;
            var anchor = _anchor ?? new Point(workArea.Right - 42, workArea.Top + 124);
            Left = Math.Clamp(anchor.X - ActualWidth, workArea.Left, Math.Max(workArea.Left, workArea.Right - ActualWidth));
            Top = Math.Clamp(anchor.Y, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - ActualHeight - 10));
        }

        private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == HotkeyMessage && wParam.ToInt64() == PanelKeyId && CanUsePanelKey())
            {
                handled = true;
                if (!IsVisible)
                {
                    Show();
                    if (!_expanded) TogglePanel_Click(this, new RoutedEventArgs());
                }
                else TogglePanel_Click(this, new RoutedEventArgs());
                if (_expanded) { Activate(); (ToolsPanel.IsVisible ? ToolsTab : GameTab).Focus(); }
                return IntPtr.Zero;
            }
            if (message == HotkeyMessage && wParam.ToInt64() == HotkeyId && IsEnabled)
            {
                if (IsVisible)
                    Hide();
                else
                    Show();
                handled = true;
            }

            return IntPtr.Zero;
        }

        private void TogglePanel_Click(object sender, RoutedEventArgs e)
        {
            _expanded = !_expanded;
            DetailsPanel.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
            LatencyBall.Visibility = _expanded ? Visibility.Collapsed : Visibility.Visible;
            if (_expanded)
            {
                if (!_preview) LoadPreferences();
                RefreshTime();
                PanelScroll.ScrollToTop();
            }
            else if (!_preview && _source?.Handle == GetForegroundWindow() && _lastGameWindow != IntPtr.Zero)
            {
                GetWindowThreadProcessId(_lastGameWindow, out uint pid);
                if (pid == _processId) SetForegroundWindow(_lastGameWindow);
            }
            Refresh();
        }

        private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (MuteButton is not null) MuteButton.Content = e.NewValue == 0 ? Local("恢复", "Unmute") : Local("静音", "Mute");
            if (_preview) { if (VolumeText is not null) VolumeText.Text = Strings.Overlay_Volume + $": {e.NewValue:0}%"; return; }
            if (!_readingVolume && _expanded && GameVolume.IsEnabled && IsCurrentActivity(_watcher.Data))
                UpdateVolume((float)(e.NewValue / 100));
        }

        private void UpdateVolume(float? requested)
        {
            float? value = IsCurrentActivity(_watcher.Data)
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
            if (_preview) { Close(); return; }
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
            if (_preview || _saving || _rejoining || !_expanded) return;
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
                    Render(_watcher.InGame, null);
                    Refresh();
                }
            });
        }

        private async void Refresh()
        {
            if (_preview) return;
            if (_closed || !IsVisible)
                return;

            ActivityData activity = _watcher.Data;
            RejoinButton.IsEnabled = !_rejoining && !_saving && IsCurrentActivity(activity) && RejoinStart(Paths.Process, activity) is not null;
            if (_expanded)
                UpdateVolume(null);
            if (!_watcher.InGame)
            {
                _regionActivity = null;
                _region = null;
                Render(false, null);
                return;
            }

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
            !_closed && IsVisible && _watcher.InGame && ReferenceEquals(_watcher.Data, activity);

        private void Render(bool connected, long? milliseconds)
        {
            _lastPing = connected ? milliseconds : null;
            ConnectionText.Text = connected ? Strings.Overlay_Connected : Strings.Overlay_NotConnected;
            LatencyText.Text = string.Format(CultureInfo.CurrentCulture, Strings.Overlay_Latency,
                _lastPing.HasValue ? $"{_lastPing} ms" : Strings.Overlay_Unavailable);
            RenderRegion();
            UpdateFrameDisplay();
        }

        private void RenderRegion()
        {
            string? region = ReferenceEquals(_regionActivity, _watcher.Data) && _watcher.InGame && App.Settings.Prop.ShowServerDetails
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
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
