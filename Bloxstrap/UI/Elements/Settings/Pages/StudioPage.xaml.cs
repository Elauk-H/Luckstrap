using System;
using System.Diagnostics;
using System.Windows;
using Bloxstrap.AppData;
using Bloxstrap.UI.ViewModels.Settings;
using Wpf.Ui.Controls;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 工作室页：显示 Roblox Studio 的安装状态，从这里直接启动，
    /// 并且提供只作用于工作室的启动设置。
    /// </summary>
    public partial class StudioPage
    {
        public StudioPage()
        {
            var viewModel = new StudioViewModel();

            // 选项行的按钮走命令绑定，结果从事件回过来，统一由页面弹 InfoBar
            viewModel.StatusRequest += (_, status) =>
                ShowStatus(status.Title, status.Message, status.Error ? InfoBarSeverity.Error : InfoBarSeverity.Success);

            DataContext = viewModel;
            InitializeComponent();

            Loaded += (_, _) => RefreshState();
            IsVisibleChanged += (_, args) => { if (args.NewValue is true && IsLoaded) RefreshState(); };
        }

        internal static bool IsInstalled => App.IsStudioVisible && File.Exists(new RobloxStudioData().ExecutablePath);

        internal static ProcessStartInfo BuildStartInfo(string launcher, string studio, bool installed, bool checkUpdates)
        {
            bool managed = !installed || checkUpdates;
            var info = new ProcessStartInfo(managed ? launcher : studio) { UseShellExecute = false };
            if (managed) info.ArgumentList.Add("-studio");
            return info;
        }

        internal static void StartStudio()
        {
            bool installed = IsInstalled;
            var info = BuildStartInfo(Paths.Process, installed ? new RobloxStudioData().ExecutablePath : String.Empty,
                installed, App.Settings.Prop.StudioCheckForUpdates);
            using var process = Process.Start(info) ?? throw new InvalidOperationException(Strings.Studio_LaunchFailed);
        }

        private void RefreshState()
        {
            bool installed = IsInstalled;

            if (installed)
            {
                StateText.Text = Strings.Studio_Installed;
                PathText.Text = new RobloxStudioData().Directory;
                PathText.Visibility = Visibility.Visible;
                LaunchButton.Content = Strings.Studio_Launch;
            }
            else
            {
                // 没装也能点：走 -studio 流程，Bootstrapper 会把工作室装到 Paths.Versions
                StateText.Text = Strings.Studio_Missing_Installable;
                PathText.Text = Paths.Versions;
                PathText.Visibility = Visibility.Visible;
                LaunchButton.Content = Strings.Studio_Install;
            }

            LaunchButton.IsEnabled = true;
            FolderButton.IsEnabled = installed;
        }

        private void OnLaunch(object sender, RoutedEventArgs e)
        {
            try
            {
                StartStudio();

                ShowStatus(Strings.Studio_Launched, "", InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("StudioPage::OnLaunch", "Failed to launch studio");
                App.Logger.WriteException("StudioPage::OnLaunch", ex);

                ShowStatus(Strings.Studio_LaunchFailed, ex.Message, InfoBarSeverity.Error);
            }
        }

        private void OnOpenFolder(object sender, RoutedEventArgs e)
        {
            if (!IsInstalled)
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{new RobloxStudioData().Directory}\"",
                    UseShellExecute = true
                });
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
