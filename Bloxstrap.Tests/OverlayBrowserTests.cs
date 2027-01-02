using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using Bloxstrap.UI.Elements.Dialogs;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bloxstrap.Tests;

public class OverlayBrowserTests
{
    [Theory]
    [InlineData("  example.org/docs?q=one%20two#part  ", "https://example.org/docs?q=one%20two#part")]
    [InlineData("HTTP://EXAMPLE.ORG:8080/a", "http://example.org:8080/a")]
    [InlineData("https://example.org/search?q=a@b", "https://example.org/search?q=a@b")]
    [InlineData("https://example.org/#/search/m/?s=a%20b&type=1", "https://example.org/#/search/m/?s=a%20b&type=1")]
    [InlineData("https://例子.example/", "https://xn--fsqu00a.example/")]
    public void AddressBarNormalizesWebAddresses(string input, string expected)
    {
        Assert.Equal(expected, OverlayBrowserControl.ParseAddress(input)?.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("not a URL")]
    [InlineData("https://")]
    [InlineData("https://user:pass@example.org/")]
    [InlineData("https://example.org@different.example/")]
    [InlineData("https://example.org/\r\nnext")]
    [InlineData(@"https://example.org\path")]
    [InlineData(@"C:\example.htm")]
    [InlineData(@"\\server\share\index.html")]
    [InlineData("//example.org/file")]
    [InlineData("file:///C:/example.htm")]
    [InlineData("about:blank")]
    [InlineData("javascript:void(0)")]
    [InlineData("data:text/plain,hello")]
    [InlineData("mailto:person@example.org")]
    [InlineData("ftp://example.org")]
    [InlineData("roblox://example.org")]
    public void InvalidOrNonWebInputIsNeverNavigable(string? input)
    {
        Assert.Null(OverlayBrowserControl.ParseAddress(input));
    }

    [Fact]
    public void OnlyUserNavigationOrItsOwnRedirectChainMayProceed()
    {
        const string web = "https://example.org/";
        Assert.True(OverlayBrowserControl.CanNavigate(web, true, false, 3, null));
        Assert.True(OverlayBrowserControl.CanNavigate(web, false, true, 3, 3));
        Assert.False(OverlayBrowserControl.CanNavigate(web, false, true, 4, 3));
        Assert.False(OverlayBrowserControl.CanNavigate(web, false, false, 3, 3));
        Assert.False(OverlayBrowserControl.CanNavigate("example.org", true, false, 3, null));
        Assert.False(OverlayBrowserControl.CanNavigate("file:///C:/example.htm", false, true, 3, 3));
        Assert.False(OverlayBrowserControl.CanNavigate("roblox://example.org", true, false, 3, null));
    }

    [HostedWindowsUiFact]
    public async Task InstalledRuntimeStartsOnBlankPageOrShowsManualFallback()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    using var control = new OverlayBrowserControl();
                    var window = new Window { Width = 780, Height = 540, Content = control, ShowActivated = false };
                    try
                    {
                        window.Show();
                        await dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Null(control.BrowserHost.Child);
                        bool installed;
                        try { installed = !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
                        catch (WebView2RuntimeNotFoundException) { installed = false; }

                        var core = await control.EnsureBrowserAsync().WaitAsync(TimeSpan.FromSeconds(30));
                        if (installed)
                        {
                            Assert.NotNull(core);
                            Assert.Equal("about:blank", core.Source);
                            Assert.True(core.Profile.IsInPrivateModeEnabled);
                            Assert.False(core.Settings.IsPasswordAutosaveEnabled);
                            Assert.False(core.Settings.IsGeneralAutofillEnabled);
                            Assert.Empty(control.BrowserAddress.Text);
                        }
                        else
                        {
                            Assert.Null(core);
                            Assert.Null(control.BrowserHost.Child);
                            Assert.Contains("WebView2", control.Heading.Text);
                            Assert.True(control.BrowserExternal.IsVisible);
                        }
                    }
                    finally { window.Close(); }
                    done.SetResult();
                }
                catch (Exception ex) { done.SetException(ex); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(40));
    }

    [Fact]
    public async Task BlankPageAndRejectedRequestsDoNotCreateBrowser()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var browser = new OverlayBrowserControl();
                browser.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal("BrowserAddress", AutomationProperties.GetAutomationId(browser.BrowserAddress));
                Assert.Empty(browser.BrowserAddress.Text);
                Assert.Null(browser.BrowserHost.Child);
                Assert.False(browser.BrowserRefresh.IsEnabled);
                Assert.False(browser.BrowserBack.IsEnabled);
                Assert.False(browser.BrowserForward.IsEnabled);
                Assert.Equal(Visibility.Collapsed, browser.BrowserExternal.Visibility);

                browser.BrowserAddress.Text = "example.org";
                Assert.Null(browser.BrowserHost.Child);
                browser.BrowserAddress.Text = "file:///C:/example.htm";
                browser.BrowserGo.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.NotEmpty(browser.BrowserStatus.Text);
                Assert.Null(browser.BrowserHost.Child);
                browser.OpenAddress(new Uri("relative", UriKind.Relative));
                Assert.Null(browser.BrowserHost.Child);
                Assert.Equal("file:///C:/example.htm", browser.BrowserAddress.Text);
                browser.Dispose();
                browser.OpenAddress(new Uri("https://example.invalid/"));
                Assert.Equal("file:///C:/example.htm", browser.BrowserAddress.Text);
                Assert.Null(browser.BrowserHost.Child);
                done.SetResult();
            }
            catch (Exception ex) { done.SetException(ex); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }
}
