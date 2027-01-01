using System.Windows;
using System.Windows.Input;
using Bloxstrap.UI.Elements.About;
using CommunityToolkit.Mvvm.Input;

namespace Bloxstrap.UI.ViewModels.Settings
{
    public class MainWindowViewModel : NotifyPropertyChangedViewModel
    {
        public ICommand OpenAboutCommand => new RelayCommand(OpenAbout);
        
        public ICommand SaveSettingsCommand => new RelayCommand(SaveSettings);
        
        public ICommand CloseWindowCommand => new RelayCommand(CloseWindow);

        public EventHandler? RequestSaveNoticeEvent;
        
        public EventHandler? RequestCloseWindowEvent;

        public bool TestModeEnabled
        {
            get => App.LaunchSettings.TestModeFlag.Active;
            set
            {
                if (value)
                {
                    var result = Frontend.ShowMessageBox(Strings.Menu_TestMode_Prompt, MessageBoxImage.Information, MessageBoxButton.YesNo);

                    if (result != MessageBoxResult.Yes)
                        return;
                }

                App.LaunchSettings.TestModeFlag.Active = value;
            }
        }

        private void OpenAbout() => new MainWindow().ShowDialog();

        private void CloseWindow() => RequestCloseWindowEvent?.Invoke(this, EventArgs.Empty);

        private void SaveSettings()
        {
            const string LOG_IDENT = "MainWindowViewModel::SaveSettings";

            if (App.FastFlags.Changed && App.FastFlags.Loaded && App.FastFlags.HasFileOnDiskChanged())
            {
                string message = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"
                    ? "悬浮窗或其他程序已更改配置。是否用当前编辑的参数覆盖磁盘上的版本？选“否”保留编辑，不写入。"
                    : "The configuration was changed outside this window. Overwrite it with your edits? Choose No to keep editing without saving.";
                if (Frontend.ShowMessageBox(message, MessageBoxImage.Warning, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            }
            App.Settings.Save();
            if (!App.Settings.LastSaveSucceeded) return;
            App.State.Save();
            if (!App.State.LastSaveSucceeded) return;
            if (App.FastFlags.Changed || !File.Exists(App.FastFlags.FileLocation))
            {
                App.FastFlags.Save();
                if (!App.FastFlags.LastSaveSucceeded) return;
            }

            foreach (var pair in App.PendingSettingTasks.ToArray())
            {
                var task = pair.Value;

                try
                {
                    if (task.Changed)
                    {
                        App.Logger.WriteLine(LOG_IDENT, $"Executing pending task '{task}'");
                        task.Execute();
                    }
                    App.PendingSettingTasks.Remove(pair.Key);
                }
                catch (Exception ex)
                {
                    App.Logger.WriteException(LOG_IDENT, ex);
                    Frontend.ShowMessageBox(String.Format(Strings.Bootstrapper_JsonManagerSaveFailed, task.Name, ex.Message), MessageBoxImage.Warning);
                    return;
                }
            }

            // Discord 的两个开关改完立刻按新配置重推一次状态
            if (Integrations.DiscordRichPresence.Current is not null)
                _ = Integrations.DiscordRichPresence.Current.SetCurrentGame();

            RequestSaveNoticeEvent?.Invoke(this, EventArgs.Empty);
        }
    }
}
