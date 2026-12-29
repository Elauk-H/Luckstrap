using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Bloxstrap.Models;
using Wpf.Ui.Common;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 「性能与画质」页：把 6 套内置配置方案画成原生卡片 + 单选圈，点「应用方案」直接写入 ClientAppSettings。
    /// </summary>
    public partial class PerformancePage
    {
        private class CardBinding
        {
            public FastFlagProfile Profile { get; set; } = new();
            public Border Card { get; set; } = new();
            public RadioButton Radio { get; set; } = new();
        }

        private readonly List<CardBinding> _cards = new();
        private FastFlagProfile? _selectedProfile;

        public PerformancePage()
        {
            InitializeComponent();
            Loaded += (_, _) => BuildCards();
        }

        private static string IconFor(string key) => key switch
        {
            "low" => "DataUsage24",
            "balanced" => "Gauge24",
            "pro" => "Flash24",
            "eco" => "Timer24",
            "clean" => "Eye24",
            "hq" => "Diamond24",
            _ => "Settings24"
        };

        private void BuildCards()
        {
            FastFlagProfileDefaults.EnsureSeededInProfilesFolder();

            ProfileCards.Items.Clear();
            _cards.Clear();

            var builtin = FastFlagProfileDefaults.GetBuiltinProfiles();
            var currentFlags = App.FastFlags.Prop;

            foreach (var profile in builtin)
            {
                string key = FastFlagProfileDefaults.KeyOf(profile.Name);
                string icon = IconFor(key);

                var radio = new RadioButton
                {
                    GroupName = "PerfProfiles",
                    Width = 22,
                    Height = 22,
                    MinWidth = 0,
                    Padding = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(12, 2, 0, 0),
                    FocusVisualStyle = null,
                    Template = BuildRadioTemplate()
                };

                var cardBorder = new Border
                {
                    Margin = new Thickness(0, 0, 12, 10),
                    Padding = new Thickness(16, 14, 16, 14),
                    CornerRadius = new CornerRadius(8),
                    Background = (Brush)FindResource("CardBackgroundFillColorDefaultBrush"),
                    BorderBrush = (Brush)FindResource("ControlStrokeColorDefaultBrush"),
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // 图标块：柔和主题色底 + Fluent 矢量图标
                var iconBox = new Border
                {
                    Width = 34,
                    Height = 34,
                    CornerRadius = new CornerRadius(8),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 0, 14, 0),
                    Background = (Brush)FindResource("ControlFillColorSecondaryBrush")
                };
                iconBox.Child = new Wpf.Ui.Controls.SymbolIcon
                {
                    Symbol = (SymbolRegular)Enum.Parse(typeof(SymbolRegular), icon),
                    FontSize = 18,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)FindResource("SystemAccentColorPrimaryBrush")
                };
                Grid.SetColumn(iconBox, 0);
                grid.Children.Add(iconBox);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var title = new TextBlock { Text = profile.Name, FontSize = 15.5, FontWeight = FontWeights.SemiBold };
                var tagline = new TextBlock
                {
                    Text = FastFlagProfileDefaults.GetTagline(profile.Name),
                    FontSize = 12,
                    Margin = new Thickness(0, 1, 0, 4),
                    Foreground = (Brush)FindResource("SystemAccentColorPrimaryBrush")
                };
                var note = new TextBlock
                {
                    Text = FastFlagProfileDefaults.GetProfileNote(profile.Name),
                    FontSize = 12,
                    MaxHeight = 36,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)FindResource("TextFillColorSecondaryBrush")
                };

                var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (string chipText in FastFlagProfileDefaults.BuildSummaryChips(profile).Take(2))
                {
                    chips.Children.Add(new Border
                    {
                        Background = (Brush)FindResource("ControlFillColorSecondaryBrush"),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 2, 6, 2),
                        Margin = new Thickness(0, 0, 6, 2),
                        Child = new TextBlock
                        {
                            Text = chipText,
                            FontSize = 11,
                            Foreground = (Brush)FindResource("TextFillColorSecondaryBrush")
                        }
                    });
                }

                info.Children.Add(title);
                info.Children.Add(tagline);
                info.Children.Add(note);
                info.Children.Add(chips);
                Grid.SetColumn(info, 1);
                grid.Children.Add(info);

                Grid.SetColumn(radio, 2);
                grid.Children.Add(radio);

                cardBorder.Child = grid;

                var binding = new CardBinding { Profile = profile, Card = cardBorder, Radio = radio };

                radio.Checked += (_, _) => SelectCard(binding, fromClick: false);
                cardBorder.MouseLeftButtonUp += (_, _) => SelectCard(binding, fromClick: true);

                _cards.Add(binding);
                ProfileCards.Items.Add(cardBorder);

                // 若当前配置已匹配该预设，预选它
                if (_selectedProfile is null && ProfileMatches(profile, currentFlags))
                    _selectedProfile = profile;
            }

            if (_selectedProfile is not null)
            {
                var existing = _cards.FirstOrDefault(c => c.Profile.Name == _selectedProfile.Name);
                if (existing is not null)
                {
                    _selectedProfile = existing.Profile;
                    existing.Radio.IsChecked = true;
                    RefreshCardBorders();
                }
            }
        }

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

        private void SelectCard(CardBinding selected, bool fromClick)
        {
            _selectedProfile = selected.Profile;
            if (selected.Radio.IsChecked != true)
                selected.Radio.IsChecked = true;

            foreach (var other in _cards)
                if (other != selected)
                    other.Radio.IsChecked = false;

            RefreshCardBorders();
        }

        private void RefreshCardBorders()
        {
            var accent = (Brush)FindResource("SystemAccentColorPrimaryBrush");
            var normal = (Brush)FindResource("ControlStrokeColorDefaultBrush");

            foreach (var c in _cards)
                c.Card.BorderBrush = ReferenceEquals(c.Profile, _selectedProfile) || (c.Radio.IsChecked == true) ? accent : normal;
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

        private static ControlTemplate BuildRadioTemplate()
        {
            const string xaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type RadioButton}'>
    <Grid Width='22' Height='22' HorizontalAlignment='Center' VerticalAlignment='Center'>
        <Ellipse x:Name='Outer' Width='18' Height='18' Stroke='#FF6E7F75' StrokeThickness='1.5' Fill='Transparent' />
        <Ellipse x:Name='Inner' Width='10' Height='10' Fill='{DynamicResource SystemAccentColorPrimaryBrush}' Visibility='Collapsed' />
    </Grid>
    <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='Outer' Property='Stroke' Value='{DynamicResource SystemAccentColorPrimaryBrush}' />
            <Setter TargetName='Outer' Property='StrokeThickness' Value='2' />
            <Setter TargetName='Inner' Property='Visibility' Value='Visible' />
        </Trigger>
        <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='Outer' Property='Stroke' Value='{DynamicResource SystemAccentColorPrimaryBrush}' />
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>";
            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private void OpenEditor_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(typeof(FastFlagEditorPage));
    }
}
