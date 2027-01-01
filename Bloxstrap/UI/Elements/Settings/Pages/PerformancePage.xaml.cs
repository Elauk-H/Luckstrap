using System.Windows;
using System.Windows.Controls;

using Bloxstrap.Models;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class PerformancePage
    {
        private FastFlagProfile? _selectedProfile;

        public PerformancePage()
        {
            InitializeComponent();
            Loaded += async (_, _) =>
            {
                BuildProfiles();
                using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                await RobloxFastFlagAllowlist.RefreshAsync(App.HttpClient, Path.Combine(Paths.Base, "Cache", "FastFlagAllowlist.json"), ct: budget.Token);
                if (IsLoaded && _selectedProfile is not null) RefreshTable(_selectedProfile);
            };
        }

        private void BuildProfiles()
        {
            FastFlagProfileDefaults.EnsureSeededInProfilesFolder();
            ProfileCards.Items.Clear();
            var profiles = FastFlagProfileDefaults.GetBuiltinProfiles();
            var selected = profiles.FirstOrDefault(profile => ProfileMatches(profile, App.FastFlags.Prop))
                ?? profiles.FirstOrDefault(profile => FastFlagProfileDefaults.KeyOf(profile.Name) == "balanced");
            foreach (var profile in profiles)
            {
                var radio = new RadioButton
                {
                    Content = profile.Name, GroupName = "PerformancePresets",
                    Style = (Style)Application.Current.FindResource("LsProfPill"),
                    Tag = profile,
                    Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(12, 6, 12, 6)
                };
                radio.Checked += (_, _) => SelectProfile(profile);
                ProfileCards.Items.Add(radio);
                radio.IsChecked = ReferenceEquals(profile, selected);
            }
        }

        private void SelectProfile(FastFlagProfile profile)
        {
            _selectedProfile = profile;
            ApplyResultBar.IsOpen = false;
            SelProfName.Text = profile.Name;
            ProfileNote.Text = FastFlagProfileDefaults.GetProfileNote(profile.Name);
            ParamCountText.Text = String.Format(Strings.Perf_ParamCountFormat, profile.Flags.Count);
            RefreshTable(profile);
        }

        private void RefreshTable(FastFlagProfile profile)
        {
            var list = global::Bloxstrap.Utility.RobloxFastFlagAllowlist.Current;
            FlagDetails.ItemsSource = profile.Flags.Select(flag => new
            {
                flag.Key, flag.Value, Purpose = DescribeFlag(flag.Key),
                Status = AllowlistStatus(flag.Key, list)
            }).ToList();
        }

        internal static string AllowlistStatus(string key, IReadOnlySet<string>? list) =>
            list is null || list.Count == 0 ? Strings.Shell_NotVerified :
            global::Bloxstrap.Utility.RobloxFastFlagAllowlist.IsAllowed(key, list) ? Strings.Perf_Allowed : Strings.Perf_Blocked;

        private static string DescribeFlag(string key) => key switch
        {
            "DFIntTaskSchedulerTargetFps" => Strings.Menu_FastFlags_Presets_FPSLimit_Title,
            "FIntRenderShadowIntensity" => Strings.Perf_Shadow,
            "FFlagDisablePostFx" => Strings.Menu_FastFlags_Presets_DisablePostFX_Title,
            "DFFlagTextureQualityOverrideEnabled" => Strings.Perf_TextureSwitch,
            "DFIntTextureQualityOverride" => Strings.Menu_FastFlags_Presets_TextureQuality_Title,
            "FIntTerrainArraySliceSize" => Strings.Perf_Terrain,
            "FIntDebugForceMSAASamples" => Strings.Menu_FastFlags_Presets_MSAA_Title,
            "FFlagDebugDisplayFPS" => Strings.Perf_FpsDisplay,
            _ => Strings.Perf_Unknown
        };

        private static bool ProfileMatches(FastFlagProfile profile, Dictionary<string, object> current)
        {
            foreach (var pair in profile.Flags)
            {
                string? cur = current.TryGetValue(pair.Key, out object? v) ? v?.ToString() : null;
                if (!String.Equals(cur, pair.Value, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        private void ApplyProfile_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedProfile is null)
                return;

            try
            {
                FastFlagProfileDefaults.ApplyToFastFlags(_selectedProfile);

                // 清掉主窗口的未保存提示状态，避免关掉设置时误报未保存
                (Window.GetWindow(this) as MainWindow)?.MarkAllSaved();

                ApplyResultBar.Title = Strings.Perf_AppliedPrefix + _selectedProfile.Name;
                ApplyResultBar.Message = Strings.Perf_ApplyDone;
                ApplyResultBar.Severity = Wpf.Ui.Controls.InfoBarSeverity.Success;
                ApplyResultBar.IsOpen = true;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("PerformancePage::ApplyProfile", ex.ToString());
                ApplyResultBar.Title = Strings.Menu_Title;
                ApplyResultBar.Message = ex.Message;
                ApplyResultBar.Severity = Wpf.Ui.Controls.InfoBarSeverity.Error;
                ApplyResultBar.IsOpen = true;
            }
        }

        private void ToggleAdvanced_Click(object sender, RoutedEventArgs e)
        {
            AdvancedPanel.Visibility = AdvancedPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OpenFastFlags_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(typeof(FastFlagsPage));

        private void OpenProfiles_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(typeof(FastFlagProfilesPage));

        private void OpenEditor_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(typeof(FastFlagEditorPage));
    }
}
