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

        public ServerOverlayWindow(ActivityWatcher watcher)
        {
            _watcher = watcher;
            InitializeComponent();

            PanelHeading.Text = Strings.Overlay_Title;
            CollapseButton.ToolTip = Strings.Common_Close;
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

        private void Rejoin_Click(object sender, RoutedEventArgs e)
        {
            ActivityData activity = _watcher.Data;
            if (!_expanded || !IsCurrentActivity(activity))
                return;

            var result = System.Windows.MessageBox.Show(this, Strings.Overlay_RejoinConfirm, Strings.Overlay_Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (result != MessageBoxResult.Yes || !_expanded || !IsCurrentActivity(activity))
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
            if (_closed || !IsVisible)
                return;

            ActivityData activity = _watcher.Data;
            RejoinButton.IsEnabled = IsCurrentActivity(activity);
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
