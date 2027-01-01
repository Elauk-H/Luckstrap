using System.Windows;
using Bloxstrap.UI.ViewModels.Installer;

namespace Bloxstrap.UI.Elements.Installer.Pages
{
    /// <summary>
    /// Interaction logic for WelcomePage.xaml
    /// </summary>
    public partial class WelcomePage
    {
        private readonly WelcomeViewModel _viewModel = new();
        private Task? _updateCheck;

        public WelcomePage()
        {
            DataContext = _viewModel;
            InitializeComponent();
            WelcomeVersionText.Text = $"Luckstrap {App.DisplayVersion}";

            LanguagePicker.ItemsSource = Locale.SupportedLocales
                .Select(entry => new KeyValuePair<string, string>(entry.Key,
                    entry.Key == "nil" ? Strings.Common_SystemDefault : entry.Value));
            LanguagePicker.SelectedValue = Locale.SupportedLocales.ContainsKey(App.Settings.Prop.Locale)
                ? App.Settings.Prop.Locale
                : "nil";
        }

        private void UiPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow window)
            {
                window.SetNextButtonText(Strings.Common_Navigation_Next);
                window.SetButtonEnabled("next", true);
            }

            _updateCheck ??= _viewModel.CheckForUpdatesAsync();
        }

        private void ApplyLanguage_Click(object sender, RoutedEventArgs e)
        {
            if (LanguagePicker.SelectedValue is string locale && Window.GetWindow(this) is MainWindow window)
                window.ChangeLanguage(locale);
        }
    }
}
