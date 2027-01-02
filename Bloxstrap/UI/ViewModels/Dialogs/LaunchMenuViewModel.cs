using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

using Bloxstrap.UI.Elements.About;

namespace Bloxstrap.UI.ViewModels.Installer
{
    public class LaunchMenuViewModel
    {
        public string Version => string.Format(Strings.Menu_About_Version, App.DisplayVersion);

        public string StudioOptionText => StudioInstallation.Find() is not null
            ? Strings.LaunchMenu_LaunchRobloxStudio
            : Strings.LaunchMenu_InstallRobloxStudio;

        public string StudioOptionNote => Strings.LaunchMenu_InstallRobloxStudio_Description;

        public Visibility StudioOptionNoteVisibility => StudioInstallation.Find() is not null ? Visibility.Collapsed : Visibility.Visible;

        public ICommand LaunchSettingsCommand => new RelayCommand(LaunchSettings);

        public ICommand LaunchRobloxCommand => new RelayCommand(LaunchRoblox);

        public ICommand LaunchRobloxStudioCommand => new RelayCommand(LaunchRobloxStudio);

        public ICommand LaunchAboutCommand => new RelayCommand(LaunchAbout);

        public event EventHandler<NextAction>? CloseWindowRequest;

        private void LaunchSettings() => CloseWindowRequest?.Invoke(this, NextAction.LaunchSettings);

        private void LaunchRoblox() => CloseWindowRequest?.Invoke(this, NextAction.LaunchRoblox);

        private void LaunchRobloxStudio()
        {
            var installation = StudioInstallation.Find();
            if (installation is null || (installation.IsManaged && App.Settings.Prop.StudioCheckForUpdates))
            {
                CloseWindowRequest?.Invoke(this, NextAction.LaunchRobloxStudio);
                return;
            }

            try
            {
                Elements.Settings.Pages.StudioPage.StartStudio(installation);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("LaunchMenu::Studio", ex);
                Frontend.ShowMessageBox($"{Strings.Studio_LaunchFailed}\n{ex.Message}", MessageBoxImage.Error);
                return;
            }
            CloseWindowRequest?.Invoke(this, NextAction.Terminate);
        }

        private void LaunchAbout() => new MainWindow().ShowDialog();
    }
}
