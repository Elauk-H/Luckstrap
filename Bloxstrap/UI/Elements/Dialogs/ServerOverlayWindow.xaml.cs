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
            BallValue.Text = "28";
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

            PanelHeading.Text = Strings.Overlay_Title;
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
                if (IsVisible)
                {
                    Refresh();
                    _timer.Start();
                }
                else
                {
                    _timer.Stop();
                }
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
            _hotkeyRegistered = RegisterHotKey(_source.Handle, HotkeyId, ControlShiftNoRepeat, KeyL);
            if (!_hotkeyRegistered)
                App.Logger.WriteLine(nameof(ServerOverlayWindow), "Could not register Ctrl+Shift+L for the server overlay");
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            if (_preview) { base.OnClosed(e); return; }
            _timer.Stop();
            _watcher.OnGameJoin -= GameChanged;
            _watcher.OnGameLeave -= GameChanged;

            if (_source is not null)
            {
                if (_hotkeyRegistered)
                    UnregisterHotKey(_source.Handle, HotkeyId);
                _source.RemoveHook(HandleMessage);
            }

            base.OnClosed(e);
        }

        private void PositionWindow()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = Math.Max(workArea.Left, workArea.Right - ActualWidth - 24);
            Top = Math.Max(workArea.Top, workArea.Bottom - ActualHeight - 24);
        }

        private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == HotkeyMessage && wParam.ToInt64() == HotkeyId)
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
            Refresh();
        }

        private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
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
                GameVolume.IsEnabled = value.HasValue;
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

        private void Rejoin_Click(object sender, RoutedEventArgs e)
        {
            if (_preview) return;
            ActivityData activity = _watcher.Data;
            string jobId = activity.JobId;
            if (!_expanded || !IsCurrentActivity(activity) || String.IsNullOrWhiteSpace(jobId))
                return;

            var result = System.Windows.MessageBox.Show(this, Strings.Overlay_RejoinConfirm, Strings.Overlay_Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (result != MessageBoxResult.Yes || !_expanded || !IsCurrentActivity(activity) || activity.JobId != jobId)
                return;

            try
            {
                activity.RejoinServerCommand.Execute(null);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(nameof(ServerOverlayWindow), ex);
                System.Windows.MessageBox.Show(this, ex.Message, Strings.Overlay_Title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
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
            RejoinButton.IsEnabled = IsCurrentActivity(activity) && !String.IsNullOrWhiteSpace(activity.JobId);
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
            BallValue.Text = milliseconds?.ToString(CultureInfo.CurrentCulture) ?? "—";
            ConnectionText.Text = connected ? Strings.Overlay_Connected : Strings.Overlay_NotConnected;
            LatencyText.Text = string.Format(CultureInfo.CurrentCulture, Strings.Overlay_Latency,
                milliseconds.HasValue ? $"{BallValue.Text} ms" : Strings.Overlay_Unavailable);
            LatencyBall.ToolTip = $"{LatencyText.Text}\n{Strings.Overlay_Source}";
            System.Windows.Automation.AutomationProperties.SetName(LatencyBall, LatencyText.Text);
            RenderRegion();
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
    }
}
