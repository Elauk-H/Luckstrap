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

        private async System.Threading.Tasks.Task ApplyAllowlistAsync()
        {
            try
            {
                string cachePath = Path.Combine(Paths.Base, "Cache", "FastFlagAllowlist.json");
                await RobloxFastFlagAllowlist.RefreshAsync(App.HttpClient, cachePath);

                var allow = RobloxFastFlagAllowlist.Current;
                if (allow is null || allow.Count == 0)
                    return;

                var disabledNames = new List<string>();
                CheckOption(ShadowsOption, allow, "FIntRenderShadowIntensity", disabledNames);
                CheckOption(PostFxOption, allow, "FFlagDisablePostFx", disabledNames);
                CheckOption(TerrainOption, allow, "FIntTerrainArraySliceSize", disabledNames);
                CheckOption(FpsOption, allow, "DFIntTaskSchedulerTargetFps", disabledNames);
                CheckOption(LightingOption, allow, "DFFlagDebugRenderForceTechnologyVoxel", disabledNames);
                CheckOption(FontPaddingOption, allow, "FIntFontSizePadding", disabledNames);
                CheckOption(TitlebarOption, allow, "FIntFullscreenTitleBarTriggerDelayMillis", disabledNames);

                if (disabledNames.Count > 0)
                {
                    PresetAllowlistBar.Message = Strings.Menu_FastFlags_AllowlistNotice + "\n• " + String.Join("\n• ", disabledNames);
                    PresetAllowlistBar.IsOpen = true;
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("FastFlagsPage::ApplyAllowlistAsync", ex);
            }
        }

        private static void CheckOption(OptionControl option, HashSet<string> allow, string flag, List<string> disabledNames)
        {
            if (RobloxFastFlagAllowlist.IsAllowed(flag, allow))
                return;

            option.IsEnabled = false;
            option.ToolTip = Strings.Menu_FastFlags_DisallowedSuffix;
            disabledNames.Add(option.Header);
        }

        private void ValidateInt32(object sender, TextCompositionEventArgs e) => e.Handled = e.Text != "-" && !Int32.TryParse(e.Text, out int _);
        
        private void ValidateUInt32(object sender, TextCompositionEventArgs e) => e.Handled = !UInt32.TryParse(e.Text, out uint _);
    }
}
