using System.Windows.Controls;
using Wpf.Ui.Controls.Interfaces;
using Wpf.Ui.Mvvm.Contracts;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

using Bloxstrap.UI.ViewModels.Installer;
using Bloxstrap.UI.Elements.Installer.Pages;
using Bloxstrap.UI.Elements.Base;
using System.Windows.Media.Animation;
using System.Reflection.Metadata.Ecma335;
using Bloxstrap.Resources;

namespace Bloxstrap.UI.Elements.Installer
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    /// 
    /// The logic behind this wizard-like interface is full of gross hacks, but there's no easy way to do this and I've tried to 
    /// make it as nice and MVVM-"""conformant""" as can possibly be ¯\_(ツ)_/¯
    /// 
    /// Page ViewModels can request changing of navigation button states through the following call flow:
    /// - Page ViewModel holds event for requesting button state change
    /// - Page CodeBehind subscribes to event on page creation
    /// - Page ViewModel invokes event when ready
    /// - Page CodeBehind receives it, gets MainWindow, and directly calls MainWindow.SetButtonEnabled()
    /// - MainWindow.SetButtonEnabled() directly calls MainWindowViewModel.SetButtonEnabled() which does the thing a voila
    /// 
    /// Page ViewModels can also be notified of when the next page button has been pressed and stop progression if needed through a callback
    /// - MainWindow has a single-set asynchronous property named NextPageCallback which is reset on every page load
    /// - This callback is called when the next page button is pressed
    /// - Page CodeBehind gets MainWindow and sets the callback to its own local function on page load
    /// - CodeBehind's local function then directly calls its ViewModel to do whatever it needs to do

    public partial class MainWindow : WpfUiWindow, INavigationWindow
    {
        internal readonly MainWindowViewModel _viewModel = new();

        private Type _currentPage = typeof(WelcomePage);

        private List<Type> _pages = new() { typeof(WelcomePage), typeof(InstallPage), typeof(CompletionPage) };

        private DateTimeOffset _lastNavigation = DateTimeOffset.Now;

        public Func<IProgress<int>, Task<bool>>? NextPageCallback;
        private bool _installing;

        public NextAction CloseAction = NextAction.Terminate;

        public bool Finished => _currentPage == _pages.Last();

        internal bool RestartForLanguageChange { get; private set; }

        internal void ChangeLanguage(string locale)
        {
            if (_currentPage != typeof(WelcomePage) || locale == App.Settings.Prop.Locale)
                return;

            Locale.Set(locale);
            App.Settings.Prop.Locale = locale;
            RestartForLanguageChange = true;
            Close();
        }

        public MainWindow()
        {
            _viewModel.CloseWindowRequest += (_, _) => CloseWindow();

            _viewModel.PageRequest += (_, type) =>
            {
                if (_installing)
                    return;

                // debounce
                if (DateTimeOffset.Now.Subtract(_lastNavigation).TotalMilliseconds < 500)
                    return;

                if (type == "next")
                    NextPage();
                else if (type == "back")
                    BackPage();

                _lastNavigation = DateTimeOffset.Now;
            };

            DataContext = _viewModel;
            InitializeComponent();

            Loaded += (_, _) =>
            {
                UpdateLangButtons();
                UpdateSteps();
            };

            App.Logger.WriteLine("MainWindow", "Initializing installer window");

            Closing += new CancelEventHandler(MainWindow_Closing);
        }

        async void NextPage()
        {
            if (NextPageCallback is { } install)
            {
                _installing = true;
                RootFrame.IsEnabled = false;
                RootStatusBar.IsEnabled = false;
                InstallProgress.Visibility = Visibility.Visible;
                UpdateSteps();
                InstallStage.Text = Strings.Installer_Install_Title;
                var progress = new Progress<int>(stage =>
                {
                    if (_installing)
                        InstallStage.Text = $"{Strings.Installer_Install_Title}  {stage} / 4";
                });
                try
                {
                    if (!await install(progress))
                        return;
                }
                catch (Exception ex)
                {
                    App.Logger.WriteException(nameof(MainWindow), ex);
                    Frontend.ShowMessageBox(ex.Message, MessageBoxImage.Error);
                    return;
                }
                finally
                {
                    _installing = false;
                    InstallProgress.Visibility = Visibility.Collapsed;
                    UpdateSteps();
                    RootFrame.IsEnabled = true;
                    RootStatusBar.IsEnabled = true;
                }
            }

            if (_currentPage == _pages.Last())
                return;

            var page = _pages[_pages.IndexOf(_currentPage) + 1];

            Navigate(page);

            SetButtonEnabled("next", page != _pages.Last());
            SetButtonEnabled("back", true);
        }

        void BackPage()
        {
            if (_currentPage == _pages.First())
                return;

            var page = _pages[_pages.IndexOf(_currentPage) - 1];

            Navigate(page);

            SetButtonEnabled("next", true);
            SetButtonEnabled("back", page != _pages.First());
        }

        void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_installing)
            {
                e.Cancel = true;
                return;
            }

            if (Finished || RestartForLanguageChange)
                return;

            var result = Frontend.ShowMessageBox(Strings.Installer_ShouldCancel, MessageBoxImage.Warning, MessageBoxButton.YesNo);

            if (result != MessageBoxResult.Yes)
                e.Cancel = true;
        }

        public void SetNextButtonText(string text) => _viewModel.SetNextButtonText(text);

        public void SetButtonEnabled(string type, bool state) => _viewModel.SetButtonEnabled(type, state);
        
        #region INavigationWindow methods

        public Frame GetFrame() => RootFrame;

        public INavigation GetNavigation() => RootNavigation;

        public bool Navigate(Type pageType)
        {
            _currentPage = pageType;
            NextPageCallback = null;
            bool navigated = RootNavigation.Navigate(pageType);
            UpdateSteps();
            return navigated;
        }

        private static Brush HexBrush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

        private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == System.Windows.WindowState.Maximized
                    ? System.Windows.WindowState.Normal
                    : System.Windows.WindowState.Maximized;
                return;
            }

            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (System.InvalidOperationException) { }
            }
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = System.Windows.WindowState.Minimized;

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void ZhLang_Click(object sender, RoutedEventArgs e)
        {
            ChangeLanguage("zh-CN");
            UpdateLangButtons();
        }

        private void EnLang_Click(object sender, RoutedEventArgs e)
        {
            ChangeLanguage("en");
            UpdateLangButtons();
        }

        private void UpdateLangButtons()
        {
            if (ZhLangBtn is null || EnLangBtn is null)
                return;

            string loc = System.Globalization.CultureInfo.CurrentUICulture.Name ?? "";
            bool zh = loc.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

            ZhLangBtn.Background = zh ? HexBrush("#2E5ED6C4") : Brushes.Transparent;
            ZhLangBtn.Foreground = zh ? HexBrush("#5ED6C4") : HexBrush("#B0FFFFFF");
            ZhLangBtn.FontWeight = zh ? FontWeights.SemiBold : FontWeights.Normal;

            EnLangBtn.Background = !zh ? HexBrush("#2E5ED6C4") : Brushes.Transparent;
            EnLangBtn.Foreground = !zh ? HexBrush("#5ED6C4") : HexBrush("#B0FFFFFF");
            EnLangBtn.FontWeight = !zh ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private void UpdateSteps()
        {
            if (StepCircle1 is null)
                return;

            int active = _installing ? 2
                : _currentPage == typeof(CompletionPage) ? 3
                : _currentPage == typeof(InstallPage) ? 1 : 0;

            var circles = new[] { StepCircle1, StepCircle2, StepCircle3, StepCircle4 };
            var nums = new[] { StepNum1, StepNum2, StepNum3, StepNum4 };
            var labels = new[] { StepText1, StepText2, StepText3, StepText4 };
            var lines = new[] { StepLine1, StepLine2, StepLine3 };

            Brush accent = (Brush)FindResource("SystemAccentColorPrimaryBrush");
            Brush onAccent = (Brush)FindResource("TextOnAccentFillColorPrimaryBrush");

            for (int i = 0; i < circles.Length; i++)
            {
                if (i < active)
                {
                    circles[i].Background = HexBrush("#225ED69B");
                    circles[i].BorderBrush = HexBrush("#555ED69B");
                    nums[i].Text = "\u2713";
                    nums[i].Foreground = HexBrush("#5ED69B");
                    labels[i].Foreground = HexBrush("#D6FFFFFF");
                }
                else if (i == active)
                {
                    circles[i].Background = accent;
                    circles[i].BorderBrush = accent;
                    nums[i].Text = (i + 1).ToString();
                    nums[i].Foreground = onAccent;
                    labels[i].Foreground = Brushes.White;
                }
                else
                {
                    circles[i].Background = Brushes.Transparent;
                    circles[i].BorderBrush = HexBrush("#33FFFFFF");
                    nums[i].Text = (i + 1).ToString();
                    nums[i].Foreground = HexBrush("#8CFFFFFF");
                    labels[i].Foreground = HexBrush("#99FFFFFF");
                }
            }

            for (int i = 0; i < lines.Length; i++)
                lines[i].Background = i < active ? accent : HexBrush("#26FFFFFF");
        }

        public void SetPageService(IPageService pageService) => RootNavigation.PageService = pageService;

        public void ShowWindow() => Show();

        public void CloseWindow() => Close();

        #endregion INavigationWindow methods
    }
}
