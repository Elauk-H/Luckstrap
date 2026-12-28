using System.Windows;
using Bloxstrap.UI.ViewModels.Settings;
using Bloxstrap.Enums;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// Interaction logic for ModsPage.xaml
    /// </summary>
    public partial class ModsPage
    {
        public ModsPage()
        {
            DataContext = new ModsViewModel();
            InitializeComponent();
        }

        private void RestoreAllButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ModsViewModel vm)
                return;

            var confirm = Frontend.ShowMessageBox(
                Strings.Menu_Mods_RestoreAll_Confirm,
                MessageBoxImage.Question,
                MessageBoxButton.YesNo);

            if (confirm != MessageBoxResult.Yes)
                return;

            try
            {
                var tasks = new Bloxstrap.Models.SettingTasks.Base.BaseTask[]
                {
                    vm.OldDeathSoundTask,
                    vm.CursorTypeTask,
                    vm.OldAvatarBackgroundTask,
                    vm.OldCharacterSoundsTask,
                    vm.EmojiFontTask,
                    vm.TextFontTask
                };

                vm.OldDeathSoundTask.NewState = false;
                vm.CursorTypeTask.NewState = CursorType.Default;
                vm.OldAvatarBackgroundTask.NewState = false;
                vm.OldCharacterSoundsTask.NewState = false;
                vm.EmojiFontTask.NewState = EmojiType.Default;
                vm.TextFontTask.NewState = "";

                foreach (var task in tasks)
                {
                    App.PendingSettingTasks.Remove(task.Name);
                    try
                    {
                        if (task.Changed)
                            task.Execute();
                    }
                    catch (Exception ex)
                    {
                        App.Logger.WriteException("ModsPage::RestoreAll", ex);
                    }
                    App.PendingSettingTasks.Remove(task.Name);
                }

                // Fresh view model re-detects state from files on disk
                DataContext = new ModsViewModel();

                Frontend.ShowMessageBox(Strings.Menu_Mods_RestoreAll_Done, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("ModsPage::RestoreAll", ex);
                Frontend.ShowMessageBox(ex.Message, MessageBoxImage.Error);
            }
        }
    }
}
