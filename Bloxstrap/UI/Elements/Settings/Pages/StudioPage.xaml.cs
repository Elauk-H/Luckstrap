using System.Windows;
using System.Windows.Threading;
using Bloxstrap.UI.ViewModels.Settings;
using Wpf.Ui.Controls;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class StudioPage
    {
        public StudioPage()
        {
            var viewModel = new StudioViewModel();
            viewModel.StatusRequest += (_, status) =>
                ShowStatus(status.Title, status.Message, status.Error ? InfoBarSeverity.Error : InfoBarSeverity.Success);

            DataContext = viewModel;
            InitializeComponent();
            ObserveInstallation(this, RefreshState);
        }

        // 另一个进程安装完成时，设置窗口未必会重新激活。只在页面可见时轮询。
        internal static void ObserveInstallation(FrameworkElement page, Action<StudioInstallation?> display)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, page.Dispatcher) { Interval = TimeSpan.FromSeconds(2) };
            System.Windows.Window? owner = null;
            void Refresh(object? sender, EventArgs e) => display(StudioInstallation.Find());
            void Stop()
            {
                timer.Stop();
                if (owner is not null) owner.Activated -= Refresh;
                owner = null;
            }
            void Observe()
            {
                Stop();
                if (!page.IsLoaded || !page.IsVisible) return;
                owner = System.Windows.Window.GetWindow(page);
                if (owner is not null) owner.Activated += Refresh;
                timer.Start();
                display(StudioInstallation.Find());
            }
            timer.Tick += Refresh;
            page.Loaded += (_, _) => Observe();
            page.Unloaded += (_, _) => Stop();
            page.IsVisibleChanged += (_, _) => Observe();
        }

        internal static ProcessStartInfo BuildStartInfo(string launcher, string studio, bool installed, bool checkUpdates)
        {
            bool managed = !installed || checkUpdates;
            var info = new ProcessStartInfo(managed ? launcher : studio) { UseShellExecute = false };
            if (managed) info.ArgumentList.Add("-studio");
            return info;
        }

        internal static ProcessStartInfo BuildStartInfo(string launcher, StudioInstallation? installation, bool checkUpdates, string? place = null)
        {
            bool update = installation is { IsManaged: true } && checkUpdates;
            var info = BuildStartInfo(launcher, installation?.ExecutablePath ?? String.Empty, installation is not null, update);
            if (place is not null)
            {
                if (installation is not null && !update)
                {
                    info.ArgumentList.Add("-task");
                    info.ArgumentList.Add("EditFile");
                    info.ArgumentList.Add("-localPlaceFile");
                }
                info.ArgumentList.Add(place);
            }
            return info;
        }

        internal static void StartStudio(StudioInstallation? installation, string? place = null)
        {
            var info = BuildStartInfo(Paths.Process, installation, App.Settings.Prop.StudioCheckForUpdates, place);
            using var process = Process.Start(info) ?? throw new InvalidOperationException(Strings.Studio_LaunchFailed);
        }

        private void RefreshState(StudioInstallation? installation)
        {
            bool installed = installation is not null;
            StateText.Text = installed ? Strings.Studio_Installed : Strings.Studio_Missing_Installable;
            PathText.Text = installation?.Folder ?? Paths.Versions;
            LaunchButton.Content = installed ? Strings.Studio_Launch : Strings.Studio_Install;
            FolderButton.IsEnabled = installed;
        }

        private void OnLaunch(object sender, RoutedEventArgs e)
        {
            try
            {
                var installation = StudioInstallation.Find();
                bool wasInstalled = FolderButton.IsEnabled;
                RefreshState(installation);
                if (wasInstalled && installation is null) return;
                StartStudio(installation);
                ShowStatus(Strings.Studio_Launched, "", InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("StudioPage::OnLaunch", ex);
                ShowStatus(Strings.Studio_LaunchFailed, ex.Message, InfoBarSeverity.Error);
            }
        }

        private void OnOpenFolder(object sender, RoutedEventArgs e)
        {
            var installation = StudioInstallation.Find();
            RefreshState(installation);
            if (installation is null) return;
            try
            {
                using var process = Process.Start(new ProcessStartInfo(installation.Folder) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("StudioPage::OnOpenFolder", ex);
                ShowStatus(Strings.Studio_FolderFailed, ex.Message, InfoBarSeverity.Error);
            }
        }

        private void ShowStatus(string title, string message, InfoBarSeverity severity)
        {
            StatusBar.Title = title;
            StatusBar.Message = message;
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }
    }
}
