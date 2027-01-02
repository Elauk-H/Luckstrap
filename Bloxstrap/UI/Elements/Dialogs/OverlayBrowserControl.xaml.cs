using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Bloxstrap.UI.Elements.Dialogs;

public partial class OverlayBrowserControl : UserControl, IDisposable
{
    private Task<CoreWebView2?>? _initialization;
    private CoreWebView2? _core;
    private DirectoryInfo? _profile;
    private Uri? _pendingAddress;
    private string? _requestedUrl;
    private CoreWebView2NavigationKind? _historyAction;
    private ulong? _navigationId;
    private bool _disposed;

    private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    public OverlayBrowserControl()
    {
        InitializeComponent();
        Label(BrowserBack, Local("后退", "Back"));
        Label(BrowserForward, Local("前进", "Forward"));
        Label(BrowserRefresh, Local("刷新", "Refresh"));
        Label(BrowserAddress, Local("网址", "Web address"));
        BrowserGo.Content = Local("前往", "Go");
        BrowserExternal.Content = Local("用默认浏览器打开", "Open in default browser");
        Heading.Text = Local("输入网址，按回车打开", "Enter a web address and press Enter");
        Hint.Text = Local("使用本机 WebView2，登录状态与默认浏览器分开。", "WebView2 uses a separate session from your default browser.");
        Loaded += (_, _) => NavigatePending();
    }

    private static void Label(Control control, string label)
    {
        control.ToolTip = label;
        AutomationProperties.SetName(control, label);
    }

    internal static Uri? ParseAddress(string? input, bool allowBareHost = true)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 8192 || input.Contains('\\') ||
            input.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format))
            return null;

        string text = input.Trim();
        if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !text.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            if (!allowBareHost || text.StartsWith('/') || text.Split('/', '?', '#')[0].Contains(':')) return null;
            text = "https://" + text;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6) ||
            uri.UserInfo.Length != 0 || !uri.IsWellFormedOriginalString()) return null;
        try
        {
            // 与内核返回的网址统一使用 ASCII 域名，避免把相似字形当成同一站点。
            return uri.HostNameType == UriHostNameType.Dns && uri.Host != uri.IdnHost
                ? new UriBuilder(uri) { Host = uri.IdnHost }.Uri : uri;
        }
        catch (UriFormatException) { return null; }
    }

    internal static bool CanNavigate(string url, bool userInitiated, bool redirect, ulong id, ulong? activeId) =>
        (redirect ? id == activeId : userInitiated) && ParseAddress(url, allowBareHost: false) != null;

    private void Address_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Go_Click(sender, e);
    }

    private void Go_Click(object sender, RoutedEventArgs e)
    {
        if (ParseAddress(BrowserAddress.Text) is { } address) OpenAddress(address);
        else InvalidAddress();
    }

    private void InvalidAddress() => BrowserStatus.Text = Local("请输入有效的 HTTP 或 HTTPS 网址。", "Enter a valid HTTP or HTTPS address.");

    internal void OpenAddress(Uri address)
    {
        if (_disposed) return;
        if (!address.IsAbsoluteUri || ParseAddress(address.OriginalString, allowBareHost: false) is not { } target)
        {
            InvalidAddress();
            return;
        }
        BrowserAddress.Text = target.AbsoluteUri;
        _pendingAddress = target;
        NavigatePending();
    }

    private async void NavigatePending()
    {
        if (_disposed || !IsLoaded || _pendingAddress == null) return;
        var core = await EnsureBrowserAsync();
        if (_disposed || _pendingAddress == null) return;
        var target = _pendingAddress;
        _pendingAddress = null;
        if (core == null) return;
        _historyAction = null;
        _requestedUrl = target.AbsoluteUri;
        try { core.Navigate(_requestedUrl); }
        catch (Exception) { NavigationFailed(); }
    }

    internal Task<CoreWebView2?> EnsureBrowserAsync() => _disposed
        ? Task.FromResult<CoreWebView2?>(null)
        : _initialization ??= InitializeBrowserAsync();

    private async Task<CoreWebView2?> InitializeBrowserAsync()
    {
        BrowserStatus.Text = Local("正在启动浏览器…", "Starting browser…");
        try
        {
            _profile = Directory.CreateTempSubdirectory("Luckstrap-Browser-");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: _profile.FullName);
            if (_disposed) return null;
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            var view = new WebView2();
            BrowserHost.Child = view;
            await view.EnsureCoreWebView2Async(environment, options);
            if (_disposed) return null;

            var core = view.CoreWebView2;
            var settings = core.Settings;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            view.AllowExternalDrop = false;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
            core.ClientCertificateRequested += (_, e) => e.Cancel = true;
            core.FrameNavigationStarting += (_, e) => e.Cancel = ParseAddress(e.Uri, allowBareHost: false) == null;
            core.NavigationStarting += NavigationStarting;
            core.NavigationCompleted += NavigationCompleted;
            core.SourceChanged += (_, _) => UpdateSource();
            core.HistoryChanged += (_, _) => UpdateHistory();
            _core = core;
            BrowserStatus.Text = string.Empty;
            BlankPage.Visibility = Visibility.Collapsed;
            return core;
        }
        catch (Exception)
        {
            if (!_disposed)
            {
                CloseBrowser();
                BrowserStatus.Text = string.Empty;
                Heading.Text = Local("无法启动 WebView2", "WebView2 could not start");
                Hint.Text = Local("请检查 Microsoft Edge WebView2 运行时，或改用默认浏览器。",
                    "Check the Microsoft Edge WebView2 Runtime or use your default browser.");
                BrowserExternal.Visibility = Visibility.Visible;
            }
            return null;
        }
    }

    private void NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // 主动调用 Navigate 或历史按钮时 WebView2 不一定标记为用户手势，只放行对应的这次请求。
        bool requested = _requestedUrl == e.Uri || _historyAction == e.NavigationKind;
        if (_disposed || !CanNavigate(e.Uri, requested || e.IsUserInitiated, e.IsRedirected, e.NavigationId, _navigationId))
        {
            e.Cancel = true;
            BrowserStatus.Text = Local("已拦截此跳转。", "Navigation blocked.");
            return;
        }
        if (requested) { _requestedUrl = null; _historyAction = null; }
        _navigationId = e.NavigationId;
        BrowserStatus.Text = Local("正在加载…", "Loading…");
    }

    private void NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_disposed || e.NavigationId != _navigationId) return;
        _navigationId = null;
        if (e.IsSuccess) BrowserStatus.Text = string.Empty;
        else NavigationFailed();
        UpdateHistory();
    }

    private void NavigationFailed()
    {
        _requestedUrl = null;
        _historyAction = null;
        BrowserStatus.Text = Local("无法打开网页，请检查网址或网络。", "Could not load the page. Check the address or connection.");
    }

    private void UpdateSource()
    {
        if (_core == null) return;
        var uri = ParseAddress(_core.Source, allowBareHost: false);
        BrowserOrigin.Text = uri?.GetLeftPart(UriPartial.Authority) ?? string.Empty;
        BrowserAddress.Text = uri?.AbsoluteUri ?? string.Empty;
        // 同页锚点切换可能只触发 SourceChanged，不应将按钮授权留给下一次导航。
        _historyAction = null;
        if (_requestedUrl == BrowserAddress.Text) _requestedUrl = null;
        BrowserAddress.ScrollToHome();
        BrowserRefresh.IsEnabled = uri != null;
    }

    private void UpdateHistory()
    {
        BrowserBack.IsEnabled = _core?.CanGoBack == true;
        BrowserForward.IsEnabled = _core?.CanGoForward == true;
    }

    private void History_Click(object sender, RoutedEventArgs e)
    {
        if (_core == null) return;
        _requestedUrl = null;
        _historyAction = sender == BrowserRefresh ? CoreWebView2NavigationKind.Reload : CoreWebView2NavigationKind.BackOrForward;
        try
        {
            if (sender == BrowserBack) _core.GoBack();
            else if (sender == BrowserForward) _core.GoForward();
            else _core.Reload();
        }
        catch (Exception) { NavigationFailed(); }
    }

    private void External_Click(object sender, RoutedEventArgs e)
    {
        if (_disposed || !BrowserExternal.IsVisible) return;
        if (ParseAddress(BrowserAddress.Text) is not { } target) { InvalidAddress(); return; }
        try { Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception) { BrowserStatus.Text = Local("无法打开默认浏览器。", "Could not open your default browser."); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pendingAddress = null;
        _initialization = null;
        CloseBrowser();
    }

    private void CloseBrowser()
    {
        _core = null;
        if (BrowserHost.Child is WebView2 view)
        {
            BrowserHost.Child = null;
            view.Dispose();
        }
        if (_profile is { } profile)
        {
            _profile = null;
            _ = Task.Run(() => DeleteProfileAsync(profile));
        }
    }

    private static async Task DeleteProfileAsync(DirectoryInfo profile)
    {
        // 浏览器进程退出后才会释放临时目录，不能在 UI 线程等待。
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try { profile.Delete(recursive: true); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Task.Delay(500); }
        }
    }
}
