using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ToggleSwitch = Wpf.Ui.Controls.ToggleSwitch;
using WpfUiWindow = Bloxstrap.UI.Elements.Base.WpfUiWindow;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class AllSettingsPage
    {
        private record Entry(string Group, string Title, string Desc, string Icon, Type PageType, string Tag);

        private static readonly List<Entry> AllEntries = new()
        {
            // 启动器与系统
            new("launcher", Strings.Menu_Integrations_Title, "Discord 状态、进服提示与活动跟踪", "Apps24", typeof(IntegrationsPage), "integrations"),
            new("launcher", Strings.Menu_Behaviour_Title, "后台更新、启动确认与语言行为", "Play24", typeof(BehaviourPage), "bootstrapper"),
            new("launcher", App.ProjectName + " " + Strings.Nav_AllSettings, "检查更新、崩溃报告、配置导入与进程优先级", "Settings24", typeof(BloxstrapPage), "bloxstrap"),
            new("launcher", Strings.Nav_Profiles, "管理、导入导出 FastFlag 配置方案文件", "Layer24", typeof(FastFlagProfilesPage), "ffprofiles"),
            new("launcher", Strings.Hub_Tools_Network, "检测 529 错误、域名延迟、hosts 与 Fleasion 残留", "Globe24", typeof(NetworkTestPage), "nettest"),
            new("launcher", Strings.Hub_Tools_Logs, "查看与打开启动器和客户端日志目录", "DocumentText24", typeof(LogsPage), "logs"),
            new("launcher", Strings.Hub_Tools_Versions, "查看本机已下载的 Roblox 客户端版本包", "FolderOpen24", typeof(VersionsPage), "versions"),

            // 游戏与个性化
            new("game", Strings.Nav_Games, "快速启动、收藏与桌面快捷方式", "PlayCircle24", typeof(GamesHubPage), "games"),
            new("game", Strings.Nav_Servers, "服务器地区选择与最近加入记录", "Globe24", typeof(ServersHubPage), "servers"),
            new("game", Strings.Nav_Accounts, "保存多个登录账号并快速切换", "PersonAccounts24", typeof(AccountsPage), "accounts"),
            new("game", Strings.Nav_Friends, "查看好友在线状态并一键加入", "People24", typeof(FriendsPage), "friends"),
            new("game", Strings.Menu_FastFlags_Title, "帧率、材质、渲染器与预设开关", "Flag24", typeof(FastFlagsPage), "fastflags"),
            new("game", Strings.Menu_FastFlagEditor_Title, "编辑原始 FastFlag 键值并清理失效项", "DocumentText24", typeof(FastFlagEditorPage), "fastflageditor"),
            new("game", Strings.Menu_Mods_Title, "光标、字体、材质与老版音效还原", "PaintBrush24", typeof(ModsPage), "mods"),
            new("game", Strings.Menu_Appearance_Title, "语言、启动画面样式与自定义图标", "Desktop24", typeof(AppearancePage), "appearance"),
        };

        private sealed record RowDef(string Category, string Title, string Desc, Func<object> Get, Action<object>? Set = null, string? ActionLabel = null, Action? ActionClick = null, Func<IEnumerable<KeyValuePair<string, string>>>? Options = null);


        private int _selectedCategory;

        private static readonly string[] Categories =
        {
            "general", "appearance", "update", "integration", "game", "about"
        };

        private List<RowDef> BuildRows() => new()
        {
            // 通用
            new("general", Strings.Set_Language, Strings.Set_LanguageDesc,
                () => App.Settings.Prop.Locale, v => ChangeLocale(v.ToString() ?? "zh-CN"),
                Options: () => Locale.SupportedLocales.Select(x => new KeyValuePair<string,string>(x.Key, x.Key == "nil" ? Strings.Common_SystemDefault : x.Value))),
            new("general", Strings.Set_ConfirmLaunch, Strings.Set_ConfirmLaunchDesc,
                () => App.Settings.Prop.ConfirmLaunches, v => { App.Settings.Prop.ConfirmLaunches = (bool)v; }),
            new("general", Strings.Set_BrowserIntercept, Strings.Set_BrowserInterceptDesc,
                () => App.Settings.Prop.InterceptBrowserLaunches, v => { App.Settings.Prop.InterceptBrowserLaunches = (bool)v; }),

            // 外观与引导
            new("appearance", Strings.Set_ThemeMode, Strings.Set_ThemeModeDesc,
                () => App.Settings.Prop.BackdropMode.ToString(), v =>
                {
                    if (Enum.TryParse<Bloxstrap.Enums.BackdropMode>(v.ToString(), out var m))
                    {
                        App.Settings.Prop.BackdropMode = m;
                        WpfUiWindow.ApplyThemeToAllWindows();
                    }
                },
                Options: () => new[]
                {
                    new KeyValuePair<string, string>("LiquidGlass", Strings.Backdrop_LiquidGlass),
                    new KeyValuePair<string, string>("Mica", Strings.Backdrop_Mica),
                    new KeyValuePair<string, string>("Acrylic", Strings.Backdrop_Acrylic),
                    new KeyValuePair<string, string>("Solid", Strings.Backdrop_Solid)
                }),
            new("appearance", Strings.Set_ShowFriends, Strings.Set_ShowFriendsDesc,
                () => App.Settings.Prop.ShowFriends, v =>
                {
                    App.Settings.Prop.ShowFriends = (bool)v;
                    (System.Windows.Application.Current.Windows.OfType<MainWindow>().FirstOrDefault())?.RefreshFriendNav();
                }),
            new("appearance", Strings.Set_ForceLang, Strings.Set_ForceLangDesc,
                () => App.Settings.Prop.ForceRobloxLanguage, v => { App.Settings.Prop.ForceRobloxLanguage = (bool)v; }),

            // 更新与下载
            new("update", Strings.Set_AutoUpdate, Strings.Set_AutoUpdateDesc,
                () => App.Settings.Prop.CheckForUpdates, v => { App.Settings.Prop.CheckForUpdates = (bool)v; }),
            new("update", Strings.Set_BgUpdate, Strings.Set_BgUpdateDesc,
                () => App.Settings.Prop.BackgroundUpdatesEnabled, v => { App.Settings.Prop.BackgroundUpdatesEnabled = (bool)v; }),
            new("update", Strings.Set_StudioUpdate, Strings.Set_StudioUpdateDesc,
                () => App.Settings.Prop.StudioCheckForUpdates, v => { App.Settings.Prop.StudioCheckForUpdates = (bool)v; }),

            // 功能与集成
            new("integration", Strings.Overlay_Title, Strings.Overlay_SettingDescription,
                () => App.Settings.Prop.ShowServerOverlay, v => { App.Settings.Prop.ShowServerOverlay = (bool)v; },
                ActionLabel: Strings.Set_PreviewBtn, ActionClick: () => global::Bloxstrap.UI.Elements.Dialogs.ServerOverlayWindow.ShowPreview(Window.GetWindow(this))),
            new("integration", Strings.Set_ShowServerDetails, Strings.Set_ShowServerDetailsDesc,
                () => App.Settings.Prop.ShowServerDetails, v => { App.Settings.Prop.ShowServerDetails = (bool)v; }),
            new("integration", Strings.Set_ActivityTracking, Strings.Set_ActivityTrackingDesc,
                () => App.Settings.Prop.EnableActivityTracking, v => { App.Settings.Prop.EnableActivityTracking = (bool)v; }),
            new("integration", Strings.Set_DiscordRpc, Strings.Set_DiscordRpcDesc,
                () => App.Settings.Prop.UseDiscordRichPresence, v => { App.Settings.Prop.UseDiscordRichPresence = (bool)v; }),

            // 游戏与参数
            new("game", Strings.Set_UseFlagManager, Strings.Set_UseFlagManagerDesc,
                () => App.Settings.Prop.UseFastFlagManager, v => { App.Settings.Prop.UseFastFlagManager = (bool)v; }),
            new("game", Strings.Set_SaveCrash, Strings.Set_SaveCrashDesc,
                () => App.Settings.Prop.SaveCrashReports, v => { App.Settings.Prop.SaveCrashReports = (bool)v; }),

            // 关于
            new("about", Strings.Set_VersionRow, App.DisplayVersion,
                () => true, null, ActionLabel: Strings.Menu_About_Title, ActionClick: () =>
                {
                    if (Window.GetWindow(this)?.DataContext is global::Bloxstrap.UI.ViewModels.Settings.MainWindowViewModel vm)
                        vm.OpenAboutCommand.Execute(null);
                }),
        };

        private readonly List<Button> _catButtons = new();

        public AllSettingsPage()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                if (CategoryList.Children.Count == 0)
                    BuildCategories();
                Rebuild();
            };
        }

        private void BuildCategories()
        {
            CategoryList.Children.Clear();
            _catButtons.Clear();

            string[] labels =
            {
                Strings.Set_CatGeneral, Strings.Set_CatAppearance, Strings.Set_CatUpdate,
                Strings.Set_CatIntegration, Strings.Set_CatGame, Strings.Set_CatAbout
            };

            for (int i = 0; i < Categories.Length; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Style = (Style)FindResource("LsGhostButton"),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(14, 9, 14, 9),
                    Margin = new Thickness(0, 0, 0, 4),
                    FontSize = 13,
                    Content = labels[i],
                    Tag = idx
                };
                btn.Click += (_, _) =>
                {
                    _selectedCategory = idx;
                    FilterBox.Text = "";
                    HighlightCategory();
                    Rebuild();
                };
                CategoryList.Children.Add(btn);
                _catButtons.Add(btn);
            }

            HighlightCategory();
        }

        private void HighlightCategory()
        {
            Brush accent = (Brush)FindResource("SystemAccentColorPrimaryBrush");

            for (int i = 0; i < _catButtons.Count; i++)
            {
                _catButtons[i].Foreground = i == _selectedCategory ? accent : (Brush)FindResource("LsText1");
                _catButtons[i].BorderBrush = i == _selectedCategory ? accent : Brushes.Transparent;
            }
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => Rebuild();

        private void Rebuild()
        {
            if (RowsPanel is null)
                return;

            RowsPanel.Children.Clear();
            string q = (FilterBox?.Text ?? "").Trim().ToLowerInvariant();
            string key = Categories[_selectedCategory];
            string[] catTitles =
            {
                Strings.Set_CatGeneral, Strings.Set_CatAppearance, Strings.Set_CatUpdate,
                Strings.Set_CatIntegration, Strings.Set_CatGame, Strings.Set_CatAbout
            };
            PanelTitle.Text = catTitles[_selectedCategory];

            var rows = BuildRows()
                .Where(r => (q.Length > 0 || r.Category == key) &&
                            (q.Length == 0 || r.Title.ToLowerInvariant().Contains(q) || r.Desc.ToLowerInvariant().Contains(q)))
                .ToList();

            foreach (var entry in AllEntries)
            {
                string category = entry.Tag switch
                {
                    "appearance" or "mods" => "appearance",
                    "nettest" or "versions" or "bootstrapper" => "update",
                    "integrations" or "friends" or "accounts" => "integration",
                    "logs" => "about", "bloxstrap" => "general", _ => "game"
                };
                if (q.Length == 0 ? category != key : !entry.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) && !entry.Tag.Contains(q)) continue;
                rows.Add(new RowDef(category, entry.Title, "", () => true, ActionLabel: Strings.Tools_Open,
                    ActionClick: () => (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(entry.PageType)));
            }
            if (q.Length > 0) PanelTitle.Text = Strings.Set_SearchPlaceholder;
            NoMatchText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var r in rows)
                RowsPanel.Children.Add(BuildRow(r));
        }

        private UIElement BuildRow(RowDef r)
        {
            var border = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = (Brush)FindResource("LsDivider"),
                Padding = new Thickness(2, 12, 2, 12)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            left.Children.Add(new TextBlock { Text = r.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("LsText1"), TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(r.Desc))
                left.Children.Add(new TextBlock { Text = r.Desc, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0), Foreground = (Brush)FindResource("LsText2"), TextWrapping = TextWrapping.Wrap });

            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            if (r.Options is not null && r.Set is not null)
            {
                var cb = new ComboBox { MinWidth = 150, Height = 32, FontSize = 12 };
                var items = r.Options().ToList();
                foreach (var kv in items)
                    cb.Items.Add(new ComboBoxItem { Content = kv.Value, Tag = kv.Key });

                string cur = r.Get()?.ToString() ?? "";
                foreach (ComboBoxItem item in cb.Items)
                {
                    if (string.Equals(item.Tag as string, cur, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(item.Content as string, cur, StringComparison.OrdinalIgnoreCase))
                    {
                        cb.SelectedItem = item;
                        break;
                    }
                }

                bool internalChange = false;
                cb.SelectionChanged += (_, _) =>
                {
                    if (internalChange || cb.SelectedItem is not ComboBoxItem { Tag: string tag })
                        return;
                    internalChange = true;
                    try { r.Set(tag); HighlightCategory(); Rebuild(); }
                    finally { internalChange = false; }
                };
                System.Windows.Automation.AutomationProperties.SetName(cb,r.Title);
                right.Children.Add(cb);
            }
            else if (r.Set is not null)
            {
                var toggle = new ToggleSwitch
                {
                    IsChecked = r.Get() is true,
                    VerticalAlignment = VerticalAlignment.Center
                };
                System.Windows.Automation.AutomationProperties.SetName(toggle,r.Title);
                if (r.Title == Strings.Overlay_Title || r.Title == Strings.Set_ShowServerDetails || r.Title == Strings.Set_DiscordRpc)
                    toggle.IsEnabled = App.Settings.Prop.EnableActivityTracking;
                toggle.Click += (_, _) =>
                {
                    r.Set(toggle.IsChecked == true);
                    if (r.Title == Strings.Set_ActivityTracking) Rebuild();
                };
                right.Children.Add(toggle);
            }

            if (r.ActionClick is not null)
            {
                var btn = new Button
                {
                    Style = (Style)FindResource("LsGhostButton"),
                    Content = r.ActionLabel ?? Strings.Tools_Open,
                    Padding = new Thickness(12, 5, 12, 5),
                    FontSize = 12,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                btn.Click += (_, _) => r.ActionClick();
                right.Children.Add(btn);
            }

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            border.Child = grid;
            return border;
        }

        private static void ChangeLocale(string locale)
        {
            App.Settings.Prop.Locale = locale;
        }
    }
}
