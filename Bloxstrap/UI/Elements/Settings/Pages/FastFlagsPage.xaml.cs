using System.Windows;
using System.Windows.Input;

using Bloxstrap.UI.ViewModels.Settings;
using Bloxstrap.UI.Elements.Controls;
using Bloxstrap.Utility;
using Wpf.Ui.Mvvm.Contracts;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// Interaction logic for FastFlagsPage.xaml
    /// </summary>
    public partial class FastFlagsPage
    {
        private bool _initialLoad = false;

        private FastFlagsViewModel _viewModel = null!;

        public FastFlagsPage()
        {
            SetupViewModel();
            InitializeComponent();
        }

        private void SetupViewModel()
        {
            _viewModel = new FastFlagsViewModel();

            _viewModel.OpenFlagEditorEvent += OpenFlagEditor;
            _viewModel.RequestPageReloadEvent += (_, _) => SetupViewModel();

            DataContext = _viewModel;
        }

        private void OpenFlagEditor(object? sender, EventArgs e)
        {
            if (Window.GetWindow(this) is INavigationWindow window)
            {
                if (App.State.Prop.ShowFFlagEditorWarning)
                    window.Navigate(typeof(FastFlagEditorWarningPage));
                else
                    window.Navigate(typeof(FastFlagEditorPage));
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            // refresh datacontext on page load to synchronize with editor page
            if (!_initialLoad)
            {
                _initialLoad = true;
            }
            else
            {
                SetupViewModel();
            }

            _ = ApplyAllowlistAsync();
        }

        private HashSet<string>? _lastAllowlist;

        private async System.Threading.Tasks.Task ApplyAllowlistAsync()
        {
            try
            {
                string cachePath = Path.Combine(Paths.Base, "Cache", "FastFlagAllowlist.json");
                await RobloxFastFlagAllowlist.RefreshAsync(App.HttpClient, cachePath);

                _lastAllowlist = RobloxFastFlagAllowlist.Current;
                ApplyAllowlistState(_lastAllowlist);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("FastFlagsPage::ApplyAllowlistAsync", ex);
            }
        }

        private void ApplyAllowlistState(HashSet<string>? allow)
        {
            bool overrideOn = App.Settings.Prop.FFlagAllowlistOverride;

            if (allow is null || allow.Count == 0)
            {
                PresetAllowlistBar.IsOpen = false;
                EnableAnywayButton.Visibility = Visibility.Collapsed;
                return;
            }

            if (overrideOn)
            {
                CheckOption(ShadowsOption, allow, "FIntRenderShadowIntensity", null, unlockAll: true);
                CheckOption(PostFxOption, allow, "FFlagDisablePostFx", null, unlockAll: true);
                CheckOption(TerrainOption, allow, "FIntTerrainArraySliceSize", null, unlockAll: true);
                CheckOption(FpsOption, allow, "DFIntTaskSchedulerTargetFps", null, unlockAll: true);
                CheckOption(LightingOption, allow, "DFFlagDebugRenderForceTechnologyVoxel", null, unlockAll: true);
                CheckOption(FontPaddingOption, allow, "FIntFontSizePadding", null, unlockAll: true);
                CheckOption(TitlebarOption, allow, "FIntFullscreenTitleBarTriggerDelayMillis", null, unlockAll: true);

                PresetAllowlistBar.Severity = Wpf.Ui.Controls.InfoBarSeverity.Warning;
                PresetAllowlistBar.Message = Strings.Menu_FastFlags_EnableAnywayNotice;
                PresetAllowlistBar.IsOpen = true;
                EnableAnywayButton.Content = Strings.Menu_FastFlags_RestoreLock;
                EnableAnywayButton.Visibility = Visibility.Visible;
                return;
            }

            var disabledNames = new List<string>();
            CheckOption(ShadowsOption, allow, "FIntRenderShadowIntensity", disabledNames, unlockAll: false);
            CheckOption(PostFxOption, allow, "FFlagDisablePostFx", disabledNames, unlockAll: false);
            CheckOption(TerrainOption, allow, "FIntTerrainArraySliceSize", disabledNames, unlockAll: false);
            CheckOption(FpsOption, allow, "DFIntTaskSchedulerTargetFps", disabledNames, unlockAll: false);
            CheckOption(LightingOption, allow, "DFFlagDebugRenderForceTechnologyVoxel", disabledNames, unlockAll: false);
            CheckOption(FontPaddingOption, allow, "FIntFontSizePadding", disabledNames, unlockAll: false);
            CheckOption(TitlebarOption, allow, "FIntFullscreenTitleBarTriggerDelayMillis", disabledNames, unlockAll: false);

            if (disabledNames.Count > 0)
            {
                PresetAllowlistBar.Severity = Wpf.Ui.Controls.InfoBarSeverity.Warning;
                PresetAllowlistBar.Message = Strings.Menu_FastFlags_AllowlistNotice + "\n• " + String.Join("\n• ", disabledNames);
                PresetAllowlistBar.IsOpen = true;
                EnableAnywayButton.Content = Strings.Menu_FastFlags_EnableAnyway;
                EnableAnywayButton.Visibility = Visibility.Visible;
            }
            else
            {
                PresetAllowlistBar.IsOpen = false;
                EnableAnywayButton.Visibility = Visibility.Collapsed;
            }
        }

        private void EnableAnywayButton_Click(object sender, RoutedEventArgs e)
        {
            App.Settings.Prop.FFlagAllowlistOverride = !App.Settings.Prop.FFlagAllowlistOverride;
            App.Settings.Save();
            ApplyAllowlistState(_lastAllowlist);
        }

        private static void CheckOption(OptionControl option, HashSet<string> allow, string flag, List<string>? disabledNames, bool unlockAll)
        {
            bool allowed = RobloxFastFlagAllowlist.IsAllowed(flag, allow);

            if (allowed || unlockAll)
            {
                option.IsEnabled = true;
                option.ToolTip = allowed ? null : Strings.Menu_FastFlags_DisallowedSuffix;
                return;
            }

            option.IsEnabled = false;
            option.ToolTip = Strings.Menu_FastFlags_DisallowedSuffix;
            disabledNames?.Add(option.Header);
        }

        private void ValidateInt32(object sender, TextCompositionEventArgs e) => e.Handled = e.Text != "-" && !Int32.TryParse(e.Text, out int _);
        
        private void ValidateUInt32(object sender, TextCompositionEventArgs e) => e.Handled = !UInt32.TryParse(e.Text, out uint _);
    }
}
