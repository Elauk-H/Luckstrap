using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Bloxstrap.UI.ViewModels.Settings;
using SymbolIcon = Wpf.Ui.Controls.SymbolIcon;
using SymbolRegular = Wpf.Ui.Common.SymbolRegular;
using ToggleSwitch = Wpf.Ui.Controls.ToggleSwitch;
using WpfUiWindow = Bloxstrap.UI.Elements.Base.WpfUiWindow;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class AllSettingsPage
    {
        private static string Local(string zh, string en) =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

        private static readonly (string Key, Func<string> Label, SymbolRegular Icon)[] Categories =
        {
            ("general", () => Strings.Set_CatGeneral, SymbolRegular.Settings24),
            ("appearance", () => Strings.Set_CatAppearance, SymbolRegular.PaintBrush24),
            ("update", () => Strings.Set_CatUpdate, SymbolRegular.ArrowDownload24),
            ("integration", () => Strings.Set_CatIntegration, SymbolRegular.Apps24),
            ("game", () => Strings.Set_CatGame, SymbolRegular.Play24),
            ("about", () => Strings.Set_CatAbout, SymbolRegular.Info24)
        };

        internal sealed record Entry(string Category, string Tag, string Title, string Desc, Type PageType)
        {
            internal bool Matches(string selected, string query) =>
                MatchesFilter(selected, query, Category, Tag, Title, Desc);
        }

        // 读取当前界面语言，不在首次打开页面时缓存翻译。
        internal static Entry[] AllEntries => new Entry[]
        {
            new("general", "bootstrapper", Strings.Menu_Behaviour_Title,
                Local("设置启动确认、后台更新或重新安装 Roblox", "Configure launch prompts, background updates or a Roblox reinstall"), typeof(BehaviourPage)),
            new("general", "bloxstrap", Local($"{App.ProjectName} 维护与诊断", $"{App.ProjectName} maintenance"),
                Local("导入配置、检查更新、导出诊断包或调整进程优先级", "Import settings, check for updates, export diagnostics or set process priority"), typeof(BloxstrapPage)),
            new("appearance", "appearance", Strings.Menu_Appearance_Title,
                Local("更改主题、语言、启动画面和图标", "Change the theme, language, launch screen and icon"), typeof(AppearancePage)),
            new("appearance", "mods", Strings.Menu_Mods_Title,
                Local("自定义光标、字体和音效，或还原模组", "Customize the cursor, fonts and sounds or reset mods"), typeof(ModsPage)),
            new("update", "nettest", Strings.Hub_Tools_Network,
                Local("排查 529 错误、hosts 冲突、域名延迟和 Fleasion 残留", "Check for error 529, hosts conflicts, network latency and leftover Fleasion settings"), typeof(NetworkTestPage)),
            new("update", "versions", Strings.Hub_Tools_Versions, Strings.Tools_VerDesc, typeof(VersionsPage)),
            new("integration", "integrations", Strings.Menu_Integrations_Title,
                Local("配置 Discord、浏览器启动和随游戏启动的程序", "Configure Discord, browser launches and apps that start with Roblox"), typeof(IntegrationsPage)),
            new("integration", "accounts", Strings.Nav_Accounts,
                Local("添加、管理和切换已保存的账号", "Add, manage and switch between saved accounts"), typeof(AccountsPage)),
            new("integration", "friends", Strings.Nav_Friends,
                Local("查看在线好友并加入他们的游戏", "See who’s online and join a friend’s game"), typeof(FriendsPage)),
            new("game", "fastflags", Strings.Menu_FastFlags_Title,
                Local("调整帧率上限、材质质量和渲染器", "Adjust the FPS limit, texture quality and renderer"), typeof(FastFlagsPage)),
            new("game", "ffprofiles", Strings.Nav_Profiles,
                Local("管理、导入和导出 FastFlag 方案", "Manage, import and export FastFlag profiles"), typeof(FastFlagProfilesPage)),
            new("game", "fastflageditor", Strings.Menu_FastFlagEditor_Title,
                Local("编辑 FastFlag 键值并清理失效项", "Edit FastFlag values and remove invalid entries"), typeof(FastFlagEditorPage)),
            new("game", "games", Strings.Nav_Games,
                Local("快速启动、收藏游戏、创建快捷方式或打开工作室", "Launch games, manage favorites, create shortcuts or open Studio"), typeof(GamesHubPage)),
            new("game", "servers", Strings.Nav_Servers,
                Local("选择服务器地区或查看最近玩过的游戏", "Choose a server region or view recently played games"), typeof(ServersHubPage)),
            new("about", "logs", Strings.Hub_Tools_Logs, Strings.Tools_LogDesc, typeof(LogsPage))
        };

        private static bool MatchesFilter(string selected, string query, string category, string key, string title, string desc)
        {
            if (string.IsNullOrWhiteSpace(query))
                return selected == category;

            string label = Categories.First(c => c.Key == category).Label();
            string text = $"{label} {title} {desc} {key}";
            return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        private sealed record RowDef(string Category, string Id, string Title, string Desc,
            Func<object>? Get = null, Action<object>? Set = null, bool RequiresTracking = false,
            string? ActionLabel = null, Action? ActionClick = null, IEnumerable<KeyValuePair<string, string>>? Options = null);

        private readonly IntegrationsViewModel _integrations = new();
        private readonly List<Action> _refreshDependencies = new();
        private string _selectedCategory = "general";

        private RowDef[] BuildRows() => new RowDef[]
        {
            new("general", "SettingsLanguage", Strings.Set_Language, Strings.Set_LanguageDesc,
                () => App.Settings.Prop.Locale, v => App.Settings.Prop.Locale = (string)v,
                Options: Locale.SupportedLocales.Select(x => new KeyValuePair<string, string>(x.Key, x.Key == "nil" ? Strings.Common_SystemDefault : x.Value))),
            new("general", "SettingsConfirmLaunch", Strings.Set_ConfirmLaunch, Strings.Set_ConfirmLaunchDesc,
                () => App.Settings.Prop.ConfirmLaunches, v => App.Settings.Prop.ConfirmLaunches = (bool)v),
            new("general", "SettingsBrowserIntercept", Strings.Set_BrowserIntercept, Strings.Set_BrowserInterceptDesc,
                () => _integrations.BrowserLaunchInterceptEnabled, v => _integrations.BrowserLaunchInterceptEnabled = (bool)v),
            new("general", "SettingsForceLanguage", Strings.Menu_Behaviour_ForceRobloxLanguage_Title, Strings.Menu_Behaviour_ForceRobloxLanguage_Description,
                () => App.Settings.Prop.ForceRobloxLanguage, v => App.Settings.Prop.ForceRobloxLanguage = (bool)v),

            new("appearance", "SettingsAutoDayNight", Local("自动昼夜", "Automatic day and night"),
                Local("07:00 白色，19:00 黑色；关闭后使用手动主题", "White at 07:00, black at 19:00. Turn off to use your manual theme."),
                () => App.Settings.Prop.AutoDayNight, v =>
                {
                    App.Settings.Prop.AutoDayNight = (bool)v;
                    WpfUiWindow.ApplyThemeToAllWindows();
                }),
            new("appearance", "SettingsBackdrop", Strings.Set_ThemeMode, Strings.Set_ThemeModeDesc,
                () => App.Settings.Prop.BackdropMode.ToString(), v =>
                {
                    App.Settings.Prop.BackdropMode = Enum.Parse<BackdropMode>((string)v);
                    WpfUiWindow.ApplyThemeToAllWindows();
                },
                Options: new Dictionary<string, string>
                {
                    [nameof(BackdropMode.LiquidGlass)] = Strings.Backdrop_LiquidGlass,
                    [nameof(BackdropMode.Mica)] = Strings.Backdrop_Mica,
                    [nameof(BackdropMode.Acrylic)] = Strings.Backdrop_Acrylic,
                    [nameof(BackdropMode.Solid)] = Strings.Backdrop_Solid
                }),
            new("appearance", "SettingsShowFriends", Strings.Set_ShowFriends, Strings.Set_ShowFriendsDesc,
                () => App.Settings.Prop.ShowFriends, v =>
                {
                    App.Settings.Prop.ShowFriends = (bool)v;
                    (Window.GetWindow(this) as MainWindow)?.RefreshFriendNav();
                }),

            new("update", "SettingsAutoUpdate", Strings.Set_AutoUpdate, Strings.Set_AutoUpdateDesc,
                () => App.Settings.Prop.CheckForUpdates, v => App.Settings.Prop.CheckForUpdates = (bool)v),
            new("update", "SettingsBackgroundUpdates", Strings.Set_BgUpdate, Strings.Menu_Behaviour_BackgroundUpdates_Description,
                () => App.Settings.Prop.BackgroundUpdatesEnabled, v => App.Settings.Prop.BackgroundUpdatesEnabled = (bool)v),
            new("update", "SettingsStudioUpdate", $"Roblox Studio · {Strings.Studio_CheckUpdates}", Strings.Studio_CheckUpdates_Description,
                () => App.Settings.Prop.StudioCheckForUpdates, v => App.Settings.Prop.StudioCheckForUpdates = (bool)v),

            new("integration", "SettingsGameOverlay", Local("游戏悬浮工具条", "Game toolbar"),
                Local("按 Shift + ~ 切换工具条。点时间打开时钟，点小窗上的锁即可常驻。下次进入游戏生效。", "Shift + ~ toggles the toolbar. Click the time for a clock. Lock a window to keep it visible. Applies next game."),
                () => App.Settings.Prop.ShowGameOverlay, v => App.Settings.Prop.ShowGameOverlay = (bool)v,
                ActionLabel: Strings.Set_PreviewBtn, ActionClick: () => global::Bloxstrap.UI.Elements.Dialogs.GameOverlayWindow.ShowPreview(Window.GetWindow(this))),
            new("integration", "SettingsActivityTracking", Strings.Set_ActivityTracking, Strings.Set_ActivityTrackingDesc,
                () => App.Settings.Prop.EnableActivityTracking, v =>
                {
                    // 跟踪关闭时保留子选项偏好，Discord 仍可显示主页状态。
                    App.Settings.Prop.EnableActivityTracking = (bool)v;
                    foreach (var refresh in _refreshDependencies) refresh();
                }),
            new("integration", "SettingsServerOverlay", Strings.Overlay_Title, Strings.Overlay_SettingDescription,
                () => _integrations.ServerOverlayEnabled, v => _integrations.ServerOverlayEnabled = (bool)v,
                ActionLabel: Strings.Set_PreviewBtn, ActionClick: () => global::Bloxstrap.UI.Elements.Dialogs.ServerOverlayWindow.ShowPreview(Window.GetWindow(this))),
            new("integration", "SettingsShowServerDetails", Strings.Set_ShowServerDetails, Strings.Set_ShowServerDetailsDesc,
                () => _integrations.ShowServerDetailsEnabled, v => _integrations.ShowServerDetailsEnabled = (bool)v, RequiresTracking: true),
            new("integration", "SettingsDiscordRpc", Strings.Set_DiscordRpc,
                Local("在 Discord 显示游戏和服务器信息。关闭活动跟踪后只显示主页状态。", "Show the game and server on Discord. Without activity tracking, only the home status is shown."),
                () => _integrations.DiscordActivityEnabled, v => _integrations.DiscordActivityEnabled = (bool)v),

            new("game", "SettingsUseFlagManager", Strings.Set_UseFlagManager, Strings.Set_UseFlagManagerDesc,
                () => App.Settings.Prop.UseFastFlagManager, v => App.Settings.Prop.UseFastFlagManager = (bool)v),
            new("about", "SettingsSaveCrashReports", Strings.Set_SaveCrash, Strings.Set_SaveCrashDesc,
                () => App.Settings.Prop.SaveCrashReports, v => App.Settings.Prop.SaveCrashReports = (bool)v),
            new("about", "SettingsVersion", Strings.Set_VersionRow, App.DisplayVersion,
                ActionLabel: Strings.Menu_About_Title, ActionClick: () =>
                {
                    if (Window.GetWindow(this)?.DataContext is MainWindowViewModel vm)
                        vm.OpenAboutCommand.Execute(null);
                })
        };

        public AllSettingsPage()
        {
            InitializeComponent();
            FilterBox.PlaceholderText = Local("搜索所有分类", "Search all categories");
            NoMatchText.Text = Local("没有匹配的设置。请换个关键词，或选择左侧分类。", "No matching settings. Try another keyword or choose a category.");
            BuildCategories();
            // 旧页可能继续复用此实例。再次显示时从设置对象读取最新值，不改动筛选和滚动位置。
            IsVisibleChanged += (_, e) =>
            {
                if (e.NewValue is true) Rebuild();
            };
        }

        private void BuildCategories()
        {
            foreach (var category in Categories)
            {
                var label = category.Label();
                var content = new DockPanel();
                content.Children.Add(new SymbolIcon { Symbol = category.Icon, FontSize = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
                content.Children.Add(new TextBlock { Text = label, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                var button = new Button
                {
                    Style = (Style)FindResource("SettingLink"), Content = content,
                    Margin = new Thickness(0, 0, 0, 3)
                };
                Identify(button, "SettingsCategory_" + category.Key, label);
                button.Click += (_, _) =>
                {
                    _selectedCategory = category.Key;
                    if (FilterBox.Text.Length != 0) FilterBox.Clear();
                    else Rebuild(resetScroll: true);
                };
                CategoryList.Children.Add(button);
            }
        }

        private void FilterBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || FilterBox.Text.Length == 0) return;
            FilterBox.Clear();
            e.Handled = true;
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (IsVisible && RowsPanel is not null) Rebuild(resetScroll: true);
        }

        private void Rebuild(bool resetScroll = false)
        {
            string query = FilterBox.Text.Trim();
            bool searching = query.Length != 0;
            for (int i = 0; i < Categories.Length; i++)
            {
                var button = (Button)CategoryList.Children[i];
                button.Tag = !searching && Categories[i].Key == _selectedCategory ? "selected" : null;
            }

            var rows = BuildRows().Where(r => MatchesFilter(_selectedCategory, query, r.Category, r.Id["Settings".Length..], r.Title, r.Desc)).ToArray();
            var entries = AllEntries.Where(e => e.Matches(_selectedCategory, query)).ToArray();
            int count = rows.Length + entries.Length;
            PanelTitle.Text = searching
                ? Local($"全部分类 · {count} 项结果", $"All categories · {count} {(count == 1 ? "result" : "results")}")
                : Categories.First(c => c.Key == _selectedCategory).Label();
            NoMatchText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _refreshDependencies.Clear();
            QuickRows.Children.Clear();
            AdvancedRows.Children.Clear();
            QuickCard.Visibility = rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            AdvancedSection.Visibility = entries.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            AdvancedTitle.Text = Local("进阶设置与工具", "Advanced settings and tools");
            AdvancedTitle.Visibility = rows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var row in rows)
            {
                if (QuickRows.Children.Count > 0)
                {
                    var divider = new Border { Height = 1 };
                    divider.SetResourceReference(Border.BackgroundProperty, "LsDivider");
                    QuickRows.Children.Add(divider);
                }
                QuickRows.Children.Add(BuildRow(row));
            }
            foreach (var entry in entries) AdvancedRows.Children.Add(BuildPageLink(entry));
            if (resetScroll) RowsScroll.ScrollToTop();
        }

        private static TextBlock Text(string value, double size, string resource)
        {
            var text = new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(TextBlock.ForegroundProperty, resource);
            return text;
        }

        private static void Identify(Control control, string id, string title, string? description = null)
        {
            AutomationProperties.SetAutomationId(control, id);
            AutomationProperties.SetName(control, title);
            if (description is not null) AutomationProperties.SetHelpText(control, description);
        }

        private static Grid RowLayout(string title, string description, UIElement controls)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var name = Text(title, 14, "LsText1");
            name.FontWeight = FontWeights.SemiBold;
            labels.Children.Add(name);
            var detail = Text(description, 12.5, "LsText2");
            detail.Margin = new Thickness(0, 3, 0, 0);
            labels.Children.Add(detail);
            grid.Children.Add(labels);
            Grid.SetColumn(controls, 1);
            grid.Children.Add(controls);
            return grid;
        }

        private Button BuildPageLink(Entry entry)
        {
            var icon = new SymbolIcon
            {
                Symbol = entry.Tag switch
                {
                    "bootstrapper" => SymbolRegular.Play24,
                    "bloxstrap" => SymbolRegular.WrenchScrewdriver20,
                    "mods" => SymbolRegular.AppsAddIn28,
                    "nettest" or "servers" => SymbolRegular.Globe24,
                    "versions" => SymbolRegular.FolderOpen24,
                    "accounts" => SymbolRegular.PersonAccounts24,
                    "friends" => SymbolRegular.People24,
                    "fastflags" => SymbolRegular.Flag24,
                    "ffprofiles" => SymbolRegular.Layer24,
                    "fastflageditor" => SymbolRegular.EditSettings24,
                    "logs" => SymbolRegular.DocumentText24,
                    _ => Categories.First(c => c.Key == entry.Category).Icon
                },
                FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0)
            };
            icon.SetResourceReference(SymbolIcon.ForegroundProperty, "SystemAccentColorPrimaryBrush");
            var arrow = new SymbolIcon { Symbol = SymbolRegular.ArrowRight24, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
            var layout = new DockPanel();
            layout.Children.Add(icon);
            layout.Children.Add(RowLayout(entry.Title, entry.Desc, arrow));
            var link = new Button { Style = (Style)FindResource("SettingDestination"), Content = layout };
            Identify(link, "SettingsPage_" + entry.Tag, entry.Title, entry.Desc);
            link.Click += (_, _) => (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(entry.PageType);
            return link;
        }

        private UIElement BuildRow(RowDef row)
        {
            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var layout = RowLayout(row.Title, row.Desc, controls);
            if (row.ActionClick is not null)
            {
                var button = new Button
                {
                    Style = (Style)FindResource("LsGhostButton"), Content = row.ActionLabel,
                    Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, row.Set is null ? 0 : 12, 0)
                };
                Identify(button, row.Id + "Action", $"{row.ActionLabel} · {row.Title}");
                button.Click += (_, _) => row.ActionClick();
                controls.Children.Add(button);
            }

            if (row.Options is not null && row.Set is not null)
            {
                var items = row.Options.ToList();
                string? current = row.Get?.Invoke()?.ToString();
                var combo = new ComboBox
                {
                    Width = 174, MinHeight = 34, FontSize = 13, DisplayMemberPath = "Value", SelectedValuePath = "Key",
                    ItemsSource = items, SelectedIndex = Math.Max(0, items.FindIndex(item => string.Equals(item.Key, current, StringComparison.OrdinalIgnoreCase)))
                };
                Identify(combo, row.Id, row.Title, row.Desc);
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedValue is string key) row.Set(key);
                };
                controls.Children.Add(combo);
            }
            else if (row.Set is not null && row.Get is not null)
            {
                var toggle = new ToggleSwitch { IsChecked = row.Get() is true, VerticalAlignment = VerticalAlignment.Center };
                Identify(toggle, row.Id, row.Title, row.Desc);
                if (row.RequiresTracking)
                {
                    string message = Local($"请先在“{Strings.Set_CatIntegration}”中开启游戏活动跟踪。", $"Turn on game activity tracking in {Strings.Set_CatIntegration} first.");
                    var hint = Text(message, 12.5, "LsText2");
                    hint.Margin = new Thickness(0, 5, 0, 0);
                    layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Grid.SetRow(hint, 1);
                    Grid.SetColumnSpan(hint, 2);
                    layout.Children.Add(hint);
                    void Refresh()
                    {
                        toggle.IsEnabled = _integrations.ActivityTrackingEnabled;
                        toggle.IsChecked = row.Get() is true;
                        hint.Visibility = toggle.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
                        AutomationProperties.SetHelpText(toggle, toggle.IsEnabled ? row.Desc : message);
                    }
                    Refresh();
                    _refreshDependencies.Add(Refresh);
                }

                void Changed(object sender, RoutedEventArgs args)
                {
                    bool value = toggle.IsChecked == true;
                    if (toggle.IsEnabled && value != (row.Get() is true)) row.Set(value);
                }
                toggle.Checked += Changed;
                toggle.Unchecked += Changed;
                controls.Children.Add(toggle);
            }

            layout.Margin = new Thickness(0, 9, 0, 9);
            return layout;
        }
    }
}
