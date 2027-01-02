using CursorType = Bloxstrap.Enums.CursorType;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using Microsoft.Win32;

using Bloxstrap.Enums;
using Bloxstrap.Models;
using Bloxstrap.Models.SettingTasks.Base;
using Bloxstrap.UI.ViewModels.Settings;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 外观工坊：把主题色板、玻璃材质、光标、音效、字体放在一个页面里。
    /// 主题与玻璃材质点选即生效并立即落盘；模组项与旧「模组」页共用同一套 SettingTasks 机制。
    /// </summary>
    public partial class AppearanceWorkshopPage
    {
        private readonly AppearanceViewModel _appearanceViewModel;
        private readonly ModsViewModel _modsViewModel = new();
        private readonly List<(ThemePreset Preset, Border Tile)> _tiles = new();
        private bool _initializing = true;
        private string? _customFontChoice;

        public AppearanceWorkshopPage()
        {
            InitializeComponent();
            _appearanceViewModel = new AppearanceViewModel(this);
            bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
            DayNightLabel.Text = zh ? "自动昼夜" : "Automatic day and night";
            DayNightHours.Text = zh ? "07:00 白色，19:00 黑色 · 本机时间" : "Light at 07:00, dark at 19:00 · Local time";
            WorkshopDayNight.ToolTip = zh ? "选择下方配色主题可切回手动模式" : "Choose a theme to switch to manual mode";
            System.Windows.Automation.AutomationProperties.SetName(WorkshopDayNight, DayNightLabel.Text);

            ThemeGrid.ItemsSource = _appearanceViewModel.Themes;
            BuildTileMap();
            RefreshSelections();

            Loaded += (_, _) =>
            {
                _initializing = true;
                CursorCombo.ItemsSource = _modsViewModel.CursorTypeTask.Selections;
                CursorCombo.SelectedItem = _modsViewModel.CursorTypeTask.NewState;
                OldDeathToggle.IsChecked = _modsViewModel.OldDeathSoundTask.NewState;
                OldWalkToggle.IsChecked = _modsViewModel.OldCharacterSoundsTask.NewState;
                _customFontChoice = _modsViewModel.TextFontTask.NewState;
                RefreshSelections();
                _initializing = false;
            };
        }

        private void BuildTileMap()
        {
            _tiles.Clear();
            // ItemContainerGenerator 在布局完成后生成容器；用遍历视觉树的方式在 Loaded 里刷新描边
            Dispatcher.BeginInvoke(new Action(() =>
            {
                foreach (var item in _appearanceViewModel.Themes)
                {
                    var container = ThemeGrid.ItemContainerGenerator.ContainerFromItem(item) as DependencyObject;
                    var tile = FindChild<Border>(container, "ThemeTile");
                    if (tile is not null)
                        _tiles.Add((item, tile));
                }
                RefreshSelections();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static T? FindChild<T>(DependencyObject? root, string name) where T : FrameworkElement
        {
            if (root is null)
                return null;

            if (root is T t && t.Name == name)
                return t;

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = FindChild<T>(VisualTreeHelper.GetChild(root, i), name);
                if (child is not null)
                    return child;
            }
            return null;
        }

        private void RefreshSelections()
        {
            var accent = (Brush)FindResource("SystemAccentColorPrimaryBrush");
            var normal = (Brush)FindResource("LsCardBorder");

            foreach (var (preset, tile) in _tiles)
            {
                tile.BorderBrush = !App.Settings.Prop.AutoDayNight && preset.Matches(App.Settings.Prop.Theme, App.Settings.Prop.AccentColor, App.Settings.Prop.ThemeStyle)
                    ? accent
                    : normal;
            }

            bool syncing = _initializing;
            _initializing = true;
            WorkshopDayNight.IsChecked = App.Settings.Prop.AutoDayNight;
            TintStrength.Value = Math.Clamp(App.Settings.Prop.GlassTintPercent,0,100);
            CardOpacity.Value = Math.Clamp(App.Settings.Prop.GlassCardPercent,0,100);
            _initializing = syncing;
            TintValue.Text = $"{TintStrength.Value:0}%";
            OpacityValue.Text = $"{CardOpacity.Value:0}%";
            GlassTuning.IsEnabled = App.Settings.Prop.BackdropMode != BackdropMode.Solid;
            switch (App.Settings.Prop.BackdropMode)
            {
                case BackdropMode.Mica: RbMica.IsChecked = true; break;
                case BackdropMode.Acrylic: RbAcrylic.IsChecked = true; break;
                case BackdropMode.Solid: RbSolid.IsChecked = true; break;
                default: RbLiquidGlass.IsChecked = true; break;
            }

            var matched = _appearanceViewModel.Themes.FirstOrDefault(p => p.Matches(App.Settings.Prop.Theme, App.Settings.Prop.AccentColor, App.Settings.Prop.ThemeStyle));
            string selected = App.Settings.Prop.AutoDayNight ? DayNightLabel.Text : matched?.Name ?? Strings.Perf_CustomCurrent;
            if (ThemeNameLabel is not null) ThemeNameLabel.Text = selected;
            if (PvThemeInfo is not null) PvThemeInfo.Text = String.Format(Strings.Home_CurrentProfileFormat, selected);
            if (PvVersionText is not null)
                PvVersionText.Text = App.DisplayVersion;
        }

        private void DayNight_Click(object sender, RoutedEventArgs e)
        {
            if (_initializing || !IsLoaded) return;
            App.Settings.Prop.AutoDayNight = WorkshopDayNight.IsChecked == true;
            App.Settings.Save();
            global::Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
            (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
            RefreshSelections();
        }

        private void ResetAppearance_Click(object sender, RoutedEventArgs e)
        {
            App.Settings.Prop.AutoDayNight = true;
            App.Settings.Prop.GlassTintPercent = 50;
            App.Settings.Prop.GlassCardPercent = 24;
            App.Settings.Prop.Theme = Theme.Dark;
            App.Settings.Prop.ThemeStyle = "Dark";
            App.Settings.Prop.AccentColor = "";
            App.Settings.Save();
            Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
            (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
            RefreshSelections();
        }

        // ThemeTile 的鼠标点击在 XAML 用 Command 绑定，这里改为给整页处理 PreviewMouseLeftButtonUp 更稳：
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);

            // 如果点在色板卡片里，找到对应 ThemePreset
            DependencyObject? node = e.OriginalSource as DependencyObject;
            while (node is not null)
            {
                if (node is Border { Name: "ThemeTile" } b)
                {
                    foreach (var (preset, tile) in _tiles)
                    {
                        if (ReferenceEquals(tile, b))
                        {
                            SelectPreset(preset);
                            return;
                        }
                    }
                    // 兜底：用 DataContext
                    if (b.DataContext is ThemePreset fromDc)
                        SelectPreset(fromDc);
                    return;
                }

                node = VisualTreeHelper.GetParent(node);
            }
        }

        private void SelectPreset(ThemePreset preset)
        {
            App.Settings.Prop.AutoDayNight = false;
            App.Settings.Prop.Theme = preset.Theme;
            App.Settings.Prop.AccentColor = preset.Accent;
            App.Settings.Prop.ThemeStyle = preset.Style;
            App.Settings.Save();

            Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
            (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
            RefreshSelections();
        }

        private void PickAccent_Click(object sender, RoutedEventArgs e)
        {
            using var picker = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (FindResource("SystemAccentColorPrimaryBrush") is SolidColorBrush accent)
                picker.Color = System.Drawing.Color.FromArgb(accent.Color.R, accent.Color.G, accent.Color.B);
            if (picker.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var rgb = picker.Color;
            App.Settings.Prop.AccentColor = $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}";
            App.Settings.Save();
            (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
            global::Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
            RefreshSelections();
        }

        private void GlassChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_initializing || !IsLoaded || GlassTuning is null || !GlassTuning.IsEnabled) return;
            var settings = App.Settings.Prop;
            settings.GlassTintPercent = (int)TintStrength.Value;
            settings.GlassCardPercent = (int)CardOpacity.Value;
            TintValue.Text = $"{settings.GlassTintPercent}%";
            OpacityValue.Text = $"{settings.GlassCardPercent}%";
            global::Bloxstrap.UI.Elements.Base.WpfUiWindow.RefreshGlassLayers();
        }

        private void Backdrop_Click(object sender, RoutedEventArgs e)
        {
            if (_initializing)
                return;

            if (ReferenceEquals(sender, RbMica))
                App.Settings.Prop.BackdropMode = BackdropMode.Mica;
            else if (ReferenceEquals(sender, RbAcrylic))
                App.Settings.Prop.BackdropMode = BackdropMode.Acrylic;
            else if (ReferenceEquals(sender, RbSolid))
                App.Settings.Prop.BackdropMode = BackdropMode.Solid;
            else
                App.Settings.Prop.BackdropMode = BackdropMode.LiquidGlass;
            GlassTuning.IsEnabled = App.Settings.Prop.BackdropMode != BackdropMode.Solid;

            App.Settings.Save();
            Bloxstrap.UI.Elements.Base.WpfUiWindow.ApplyThemeToAllWindows();
            (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();
        }

        private void CursorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing || CursorCombo.SelectedItem is not CursorType ct)
                return;

            _modsViewModel.CursorTypeTask.NewState = ct;
        }

        private void ModSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            if (_initializing)
                return;

            _modsViewModel.OldDeathSoundTask.NewState = OldDeathToggle.IsChecked == true;
            _modsViewModel.OldCharacterSoundsTask.NewState = OldWalkToggle.IsChecked == true;
        }

        private void ChooseFont_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = $"{Strings.Menu_FontFiles}|*.ttf;*.otf;*.ttc"
            };

            if (dialog.ShowDialog() == true)
                _customFontChoice = dialog.FileName;
        }

        private void ResetFont_Click(object sender, RoutedEventArgs e)
        {
            _customFontChoice = "";
        }

        private void ApplyMods_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _modsViewModel.CursorTypeTask.NewState = CursorCombo.SelectedItem is CursorType ct ? ct : CursorType.Default;
                _modsViewModel.OldDeathSoundTask.NewState = OldDeathToggle.IsChecked == true;
                _modsViewModel.OldCharacterSoundsTask.NewState = OldWalkToggle.IsChecked == true;
                _modsViewModel.TextFontTask.NewState = _customFontChoice ?? "";

                var tasks = new BaseTask[]
                {
                    _modsViewModel.CursorTypeTask,
                    _modsViewModel.OldDeathSoundTask,
                    _modsViewModel.OldCharacterSoundsTask,
                    _modsViewModel.TextFontTask
                };

                foreach (var task in tasks)
                {
                    App.PendingSettingTasks.Remove(task.Name);
                    if (task.Changed)
                        task.Execute();
                    App.PendingSettingTasks.Remove(task.Name);
                }

                App.Settings.Save();
                if (!App.Settings.LastSaveSucceeded) return;
                (Window.GetWindow(this) as MainWindow)?.MarkSettingsSaved();

                WorkshopStatusBar.Title = Strings.Nav_AppearanceWorkshop;
                WorkshopStatusBar.Message = Strings.Workshop_ModsSaved;
                WorkshopStatusBar.Severity = Wpf.Ui.Controls.InfoBarSeverity.Success;
                WorkshopStatusBar.IsOpen = true;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("AppearanceWorkshopPage::ApplyMods", ex.ToString());
                Frontend.ShowMessageBox(ex.Message, MessageBoxImage.Error);
            }
        }
    }
}
