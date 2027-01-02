using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using Wpf.Ui.Controls.Interfaces;
using Wpf.Ui.Mvvm.Contracts;

using Bloxstrap.Integrations;
using Bloxstrap.UI.Elements.Controls;
using Bloxstrap.UI.Elements.Settings.Pages;
using Bloxstrap.UI.ViewModels.Settings;

namespace Bloxstrap.UI.Elements.Settings
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : INavigationWindow
    {
        private Models.Persistable.WindowState _state => App.State.Prop.SettingsWindow;

        // ── 设置页外壳（搜索 / 脏状态 / 快捷键）的状态 ────────────────

        /// <summary>打开窗口时的设置快照，用来判断有没有未保存的更改</summary>
        internal readonly record struct SavedValues(string Settings, string State, string Flags);
        private SavedValues _savedSnapshot;

        private readonly DispatcherTimer _dirtyTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };

        private readonly List<Wpf.Ui.Controls.NavigationItem> _navItems = new();

        private readonly Dictionary<Wpf.Ui.Controls.NavigationItem, Visibility> _defaultNavVisibility = new();

        public MainWindow(bool showAlreadyRunningWarning)
        {
            var viewModel = new MainWindowViewModel();

            viewModel.RequestSaveNoticeEvent += (_, _) =>
            {
                SettingsSavedSnackbar.Show();
                MarkSaved();
            };
            viewModel.RequestCloseWindowEvent += (_, _) => Close();

            DataContext = viewModel;

            InitializeComponent();

            bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
            MusicHeaderLabel.Text = zh ? "音乐" : "Music";
            MusicHeaderButton.ToolTip = zh ? "打开音乐播放器" : "Open music player";
            System.Windows.Automation.AutomationProperties.SetName(MusicHeaderButton, (string)MusicHeaderButton.ToolTip);
            App.Logger.WriteLine("MainWindow", "Initializing settings window");

#if DEBUG // easier access
            EditorWarningNavItem.Visibility = Visibility.Visible;
#endif

            if (showAlreadyRunningWarning)
                ShowAlreadyRunningSnackbar();

            LoadState();
            SizeChanged += (_, _) =>
            {
                RailScroll.Tag = ActualHeight < 674 ? "compact-rail" : null;
                if (!IsLoaded) return;
                bool narrow = ActualWidth < DrawerThreshold;
                if (_narrow != narrow)
                {
                    _narrow = narrow;
                    _drawerOpen = false;
                    UpdateFriendsRail();
                }
            };

            // 收集导航项和默认可见性，搜索过滤完之后要能还原回去
            foreach (var item in RootNavigation.Items.Concat(RootNavigation.Footer).OfType<Wpf.Ui.Controls.NavigationItem>())
            {
                _navItems.Add(item);
                _defaultNavVisibility[item] = item.Visibility;
            }

            BuildSettingIndex();

            // 设置是直接改 App.Settings.Prop 的，没有变更通知。这里记一份序列化快照，
            // 定时比一下就知道有没有改过 —— Save 按钮和关闭提示都靠它
            _savedSnapshot = CaptureSettingsSnapshot();
            RefreshDirtyState();

            _dirtyTimer.Tick += (_, _) => RefreshDirtyState();
            _dirtyTimer.Start();

            PreviewKeyDown += MainWindow_PreviewKeyDown;

            // 右上角账号卡要读登录态再打网络请求，异步做，别卡窗口
            // Use the committed page, not the previous content during the navigation request.
            RootFrame.Navigated += (_, e) =>
            {
                if (e.Content is not System.Windows.Controls.Page page || !ReferenceEquals(e.Navigator, RootFrame)) return;
                if (page is GamesHubPage games) games.HubTabs.SelectedIndex = _pendingHubTab;
                else if (page is ServersHubPage servers) servers.HubTabs.SelectedIndex = _pendingHubTab;
                _pendingHubTab = 0;
                SyncNavigation(page.GetType());
            };

            Loaded += (_, _) =>
            {
                VersionTag.Text = App.DisplayVersion;
                RefreshFriendNav();
                LoadCurrentAccount();
            };

            // 默认页放在窗口画出来之后再导航。
            // 在 Loaded 里导航会和 Wpf.Ui 的切页动画抢时序，页面停在透明度 0，右边一片空白
            ContentRendered += (_, _) => Navigate(typeof(HomePage));

            // 切号后刷新
            Activated += (_, _) =>
            {
                string? blob = SafeReadBlob();

                if (blob != _shownBlob && IsLoaded)
                    RefreshAccount();
                if (IsLoaded && !App.FastFlags.Changed && App.FastFlags.Loaded && RootFrame.Content is not FastFlagEditorPage)
                {
                    // The overlay writes in the watcher process. Never reset damaged files or discard local edits.
                    try
                    {
                        if (!App.FastFlags.ReloadExternalFlags()) return;
                        _savedSnapshot = _savedSnapshot with { Flags = JsonSerializer.Serialize(App.FastFlags.Prop) };
                        if (RootFrame.Content is HomePage home) home.RefreshHomeState();
                        if (RootFrame.Content is PerformancePage perf) perf.BuildProfiles();
                    }
                    catch (Exception ex) { App.Logger.WriteLine("Settings::RefreshFlags", ex.GetType().Name); }
                }
            };
        }

        // ── 新启动器主界面导航辅助 ────────────────────────────────────

        private static readonly HashSet<string> PrimaryNavTags = new(StringComparer.OrdinalIgnoreCase)
        {
            "home", "workshop", "performance", "games", "accounts", "friends", "tools", "allsettings"
        };

        private void SyncNavigation(Type pageType)
        {
            RootFrame.Background = Brushes.Transparent;
            _showingFriendsPage = pageType == typeof(FriendsPage);
            FriendsHeaderButton.Visibility = _showingFriendsPage ? Visibility.Collapsed : Visibility.Visible;
            _drawerOpen = false;
            UpdateFriendsRail();
            UpdateRailState(pageType);

            bool isPrimary = false;
            foreach (var item in _navItems)
            {
                if (item.PageType == pageType && item.Tag is string s && PrimaryNavTags.Contains(s))
                {
                    isPrimary = true;
                    break;
                }
            }

            if (BackToAllSettingsBar is not null)
            {
                BackToAllSettingsBar.Visibility = isPrimary ? Visibility.Collapsed : Visibility.Visible;
                if (!isPrimary) SettingsDetailTitle.Text = _navItems.FirstOrDefault(item => item.PageType == pageType)?.Content?.ToString() ?? String.Empty;
                AllSettingsNavItem.IsActive = !isPrimary || pageType == typeof(AllSettingsPage);
            }
        }

        // ── 自绘外壳（标题栏 + 左侧窄栏）────────────────────────────────

        /// <summary>按当前页面同步左侧窄栏的选中态（窄栏是自绘的 RadioButton，页面类型到 tag 的映射走导航项表）</summary>
        private void UpdateRailState(Type? pageType)
        {
            string? currentTag = null;
            if (pageType is not null)
            {
                var item = _navItems.FirstOrDefault(x => x.PageType == pageType);
                if (item is not null)
                    currentTag = TagOf(item);
            }

            RadioButton[] railItems =
            {
                RailLaunch, RailProfiles, RailAppearance, RailFriends, RailAccounts, RailTools, RailSettings
            };

            _syncingRail = true;
            try
            {
                foreach (var rail in railItems)
                {
                    bool active = currentTag is not null &&
                        String.Equals(rail.Tag as string, currentTag, StringComparison.OrdinalIgnoreCase);
                    if (rail.IsChecked != active)
                        rail.IsChecked = active;
                }
            }
            finally { _syncingRail = false; }
        }

        private bool _syncingRail;

        private void Rail_Checked(object sender, RoutedEventArgs e)
        {
            // UI Automation and keyboard selection do not necessarily generate a Click.
            if (!_syncingRail && sender is RadioButton { Tag: string tag } rail && ReferenceEquals(e.OriginalSource, rail))
                NavigateToTag(tag);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                    // 鼠标已经松开时 DragMove 会抛异常，忽略
                }
            }
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = System.Windows.WindowState.Minimized;

        private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        private void ToggleMaximize()
            => WindowState = WindowState == System.Windows.WindowState.Maximized
                ? System.Windows.WindowState.Normal
                : System.Windows.WindowState.Maximized;

        internal void SetOnlineCount(int? count)
        {
            FriendsHeaderLabel.Text = count.HasValue ? String.Format(Strings.Shell_Online, count.Value) : Strings.Rail_Friends;
            SidebarTitle.Text = count.HasValue ? Strings.Friends_SidebarTitle + "  ·  " + FriendsHeaderLabel.Text : Strings.Friends_SidebarTitle;
        }

        private const double DrawerThreshold = 1160;
        private bool _narrow, _drawerOpen, _friendsRailOpen, _showingFriendsPage;

        private void MusicHeader_Click(object sender, RoutedEventArgs e) =>
            global::Bloxstrap.UI.Elements.Dialogs.GameOverlayWindow.ShowPlayer(this);

        private void FriendsHeader_Click(object sender, RoutedEventArgs e)
        {
            if (_narrow) _drawerOpen = !_drawerOpen;
            else _friendsRailOpen = !_friendsRailOpen;
            UpdateFriendsRail();
        }

        private void CollapseFriendsRail_Click(object sender, RoutedEventArgs e)
        {
            if (_narrow) _drawerOpen = false;
            else _friendsRailOpen = false;
            UpdateFriendsRail();
            FriendsHeaderButton.Focus();
            e.Handled = true;
        }

        private void UpdateFriendsRail()
        {
            if (FriendsHost is null || FriendsRail is null) return;
            bool visible = !_showingFriendsPage && (_narrow ? _drawerOpen : _friendsRailOpen);
            Grid.SetColumn(FriendsRail, _narrow ? 0 : 1);
            FriendsRail.SetResourceReference(Border.BackgroundProperty, _narrow ? "LsDrawerBg" : "LsRailBg");
            FriendsScrim.Visibility = _narrow && visible ? Visibility.Visible : Visibility.Collapsed;
            RootFrame.IsEnabled = !(visible && _narrow);
            FriendsRail.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible)
            {
                FriendsHost.Children.Clear();
                SetOnlineCount(null);
            }
            else if (FriendsHost.Children.Count == 0)
            {
                // Give the compact Page a private, disposable journal. Rapid close/reopen
                // must not race with Frame.Navigate(null) or resurrect the old account.
                var frame = new Frame
                {
                    JournalOwnership = System.Windows.Navigation.JournalOwnership.OwnsJournal,
                    NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden,
                    Background = Brushes.Transparent
                };
                FriendsHost.Children.Add(frame);
                frame.Navigate(new FriendsPage(compact: true));
            }
        }

        private int _pendingHubTab;
        internal void ShowHub(string tag, int tab)
        {
            if (tab < 0 || (tag == "games" ? tab >= 5 : tag != "servers" || tab >= 2)) return;
            if (tag == "games" && RootFrame.Content is GamesHubPage games) games.HubTabs.SelectedIndex = tab;
            else if (tag == "servers" && RootFrame.Content is ServersHubPage servers) servers.HubTabs.SelectedIndex = tab;
            else
            {
                _pendingHubTab = tab;
                if (!Navigate(tag == "games" ? typeof(GamesHubPage) : typeof(ServersHubPage))) _pendingHubTab = 0;
            }
        }

        private void BackToAllSettings_Click(object sender, RoutedEventArgs e)
            => NavigateToTag("allsettings");

        /// <summary>供首页、性能页、外观工坊等内页跳转左侧导航项或全部设置卡片</summary>
        public void NavigateToTag(string tag)
        {
            var item = _navItems.FirstOrDefault(x => String.Equals(TagOf(x), tag, StringComparison.OrdinalIgnoreCase) && x.PageType is not null);
            if (item?.PageType is not null)
            {
                if (!Navigate(item.PageType)) return;
                // Footer 里的隐藏项在左侧高亮上不显示，手动把「全部设置」高亮并露出返回条
                if (!PrimaryNavTags.Contains(tag))
                {
                    RootNavigation.SelectedPageIndex = -1;
                    AllSettingsNavItem.IsActive = true;
                    BackToAllSettingsBar.Visibility = Visibility.Visible;
                }
            }
        }

        /// <summary>跳转到未直接挂在左侧的完整页面（FastFlag 编辑器、详细预设等）</summary>
        public void OpenLegacyPage(Type pageType)
        {
            if (!Navigate(pageType)) return;
            RootNavigation.SelectedPageIndex = -1;
            AllSettingsNavItem.IsActive = true;
            if (BackToAllSettingsBar is not null)
                BackToAllSettingsBar.Visibility = Visibility.Visible;
        }

        // Each file has its own saved baseline. A theme write cannot commit flags or pending tasks.
        public void MarkFlagsSaved()
        {
            if (App.FastFlags.LastSaveSucceeded)
                _savedSnapshot = _savedSnapshot with { Flags = JsonSerializer.Serialize(App.FastFlags.OriginalProp) };
            RefreshDirtyState();
        }

        internal void MarkSettingsSaved()
        {
            if (App.Settings.LastSaveSucceeded)
                _savedSnapshot = _savedSnapshot with { Settings = JsonSerializer.Serialize(App.Settings.Prop) };
            RefreshDirtyState();
        }

        private static SavedValues CaptureSettingsSnapshot() => new(
            JsonSerializer.Serialize(App.Settings.Prop), JsonSerializer.Serialize(App.State.Prop),
            JsonSerializer.Serialize(App.FastFlags.Prop));

        private bool _isDirty;

        private void RefreshDirtyState()
        {
            var current = CaptureSettingsSnapshot();
            bool dirty = current != _savedSnapshot || App.PendingSettingTasks.Values.Any(task => task.Changed);

            _isDirty = dirty;

            UnsavedIndicator.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;

            // 没改动的时候 Save 按钮是灰的；改了才亮起来。窗口刚打开时靠这里把按钮置灰
            SaveButton.IsEnabled = dirty;
        }

        /// <summary>保存成功后调用：重新记快照，把脏状态清掉</summary>
        private void MarkSaved()
        {
            _savedSnapshot = CaptureSettingsSnapshot();
            RefreshDirtyState();
        }

        // ── 导航搜索 ──────────────────────────────────────────────────

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
            => ApplySearch(SearchBox.Text);

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SearchBox.Text = "";
                e.Handled = true;
                return;
            }

            if (String.IsNullOrWhiteSpace(SearchBox.Text) || _results.Count == 0)
                return;

            if (e.Key is Key.Down or Key.Up)
            {
                SearchResultsList.Focus();
                SearchResultsList.SelectedIndex = e.Key == Key.Down ? 0 : _results.Count - 1;
                SearchResultsList.ScrollIntoView(SearchResultsList.SelectedItem);
                e.Handled = true;
                return;
            }

            if (e.Key != Key.Enter)
                return;

            OpenSearchResult(_results[0]);
            e.Handled = true;
        }

        private void OnSearchResultsKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SearchBox.Text = "";
                SearchBox.Focus();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter && SearchResultsList.SelectedItem is SearchResultEntry entry)
            {
                OpenSearchResult(entry);
                e.Handled = true;
                return;
            }

            // 在列表里继续输入字符时，自动把焦点还给搜索框接着打字
            if (e.Key is >= Key.A and <= Key.Z || e.Key is >= Key.D0 and <= Key.D9)
            {
                SearchBox.Focus();
                SearchBox.CaretIndex = SearchBox.Text.Length;
            }
        }

        // 搜索关键词：导航项标题 / Tag / 类名之外，再按页面内容补同义词。
        // 不然搜「更新」「崩溃」「帧率」这类设置项名词一个页面都匹配不到（它们藏在页面内容里，不在标题里）
        private static readonly Dictionary<string, string[]> SearchKeywords = new()
        {
            ["bloxstrap"] = new[] { "更新", "update", "检查更新", "崩溃", "crash", "报告", "诊断", "版本", "日志" },
            ["integrations"] = new[] { "overlay", "ctrl+shift+l", "悬浮窗", "集成", "discord", "rpc", "状态", "服务器位置", "活动", "账号", "cookie" },
            ["bootstrapper"] = new[] { "启动", "多开", "后台更新", "退出", "确认", "快捷方式", "行为" },
            ["games"] = new[] { "游戏", "最近玩过", "收藏", "历史", "最近" },
            ["servers"] = new[] { "服务器", "历史", "地区", "延迟", "ping" },
            ["accounts"] = new[] { "账号", "切换", "登录", "cookie" },
            ["friends"] = new[] { "好友", "在线", "游戏中", "加入" },
            ["mods"] = new[] { "模组", "光标", "字体", "声音", "材质" },
            ["fastflags"] = new[] { "fastflags", "fflag", "帧率", "fps", "画质", "渲染", "性能", "延迟" },
            ["ffprofiles"] = new[] { "预设", "配置", "profile" },
            ["nettest"] = new[] { "529", "hosts", "network" },
            ["logs"] = new[] { "log" },
            ["versions"] = new[] { "client version" },
            ["tools"] = new[] { "工具", "清理", "缓存", "日志", "安装", "卸载" },
            ["appearance"] = new[] { "外观", "主题", "颜色", "语言", "图标", "风格", "个性化" },
            ["fastflageditor"] = new[] { "fastflags", "编辑", "高级" },
        };

        private static bool NavItemMatches(Wpf.Ui.Controls.NavigationItem item, string query)
        {
            string title = item.Content?.ToString() ?? "";

            if (SettingSearch.Matches(title, query))
                return true;

            // XAML 里写的是 FrameworkElement.Tag（如 Tag="bloxstrap"）。Wpf.Ui 的 PageTag 会被自动填成
            // 本地化后的 Content 文本（"performance & graphics" 之类），不能当标签用，统一走 TagOf
            string tag = TagOf(item);

            if (tag.Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;

            if ((item.PageType?.Name ?? "").Contains(query, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!String.IsNullOrEmpty(tag) && SearchKeywords.TryGetValue(tag, out string[]? words))
            {
                foreach (string word in words)
                {
                    if (word.Contains(query, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        // ── 设置项索引：搜到页面里的具体设置项时列进结果，点一下跳到所在页并高亮该卡片 ──

        private sealed record SettingEntry(string PageTag, string Text);

        private sealed record SearchResultEntry(string PageTag, string Title, string Subtitle, string HighlightText);

        private readonly List<SettingEntry> _settingIndex = new();
        private readonly List<SearchResultEntry> _results = new();

        private void BuildSettingIndex()
        {
            void Add(string tag, string text)
            {
                if (!String.IsNullOrWhiteSpace(text))
                    _settingIndex.Add(new SettingEntry(tag, text));
            }

            // Luckstrap 页
            Add("bloxstrap", Strings.Menu_Bloxstrap_CheckNow_Title);
            Add("bloxstrap", Strings.Menu_Bloxstrap_CrashReports_Title);
            Add("bloxstrap", Strings.Menu_Bloxstrap_ExportData_Title);
            Add("bloxstrap", Strings.Menu_Bloxstrap_Version_Title);
            Add("bloxstrap", Strings.Menu_Behaviour_AutoUpdate_Title);
            Add("bloxstrap", Strings.Menu_Behaviour_ProcessPriority_Title);
            Add("bloxstrap", Strings.Menu_Behaviour_ShowFriends_Title);
            Add("bloxstrap", Strings.Accounts_ExportBundleTitle);

            // 启动器页
            Add("bootstrapper", Strings.Menu_Behaviour_BackgroundUpdates_Title);
            Add("bootstrapper", Strings.Menu_Behaviour_ForceRobloxReinstall_Title);
            Add("bootstrapper", Strings.Menu_Behaviour_ConfirmLaunches_Title);
            Add("bootstrapper", Strings.Menu_Behaviour_ForceRobloxLanguage_Title);

            // 附属功能页
            Add("integrations", Strings.Menu_Integrations_EnableActivityTracking_Title);
            Add("integrations", Strings.Menu_Integrations_ShowGameActivity_Title);
            Add("integrations", Strings.Menu_Integrations_QueryServerLocation_Title);
            Add("integrations", Strings.Overlay_Title);
            Add("integrations", Strings.Menu_Integrations_ShowAccountOnProfile_Title);
            Add("integrations", Strings.Menu_Integrations_BrowserLaunch_Title);
            Add("integrations", Strings.Menu_Integrations_DesktopApp_Title);
            Add("integrations", Strings.Menu_Integrations_AllowActivityJoining_Title);

            // FFlags 页
            Add("fastflags", Strings.Menu_FastFlags_Presets_FPSLimit_Title);
            Add("fastflags", Strings.Menu_FastFlags_Presets_LightingTechnology_Title);
            Add("fastflags", Strings.Menu_FastFlags_Presets_RenderingMode_Title);
            Add("fastflags", Strings.Menu_FastFlags_Presets_TextureQuality_Title);
            Add("fastflags", Strings.Menu_FastFlags_Presets_MSAA_Title);
            Add("fastflags", Strings.Menu_FastFlags_Presets_DisablePostFX_Title);
            Add("fastflags", Strings.Menu_FastFlags_Presets_DisablePlayerShadows_Title);
            Add("fastflags", Strings.Menu_FastFlags_ManagerEnabled_Title);
            Add("fastflags", Strings.Menu_FastFlags_Reset_Title);

            // 个性化页
            Add("appearance", Strings.Menu_Appearance_Language_Title);
            Add("appearance", Strings.Menu_Appearance_Global_Theme_Title);
            Add("appearance", Strings.Menu_Appearance_Style_Title);
            Add("appearance", Strings.Menu_Appearance_Icon_Title);
            Add("appearance", Strings.Menu_Appearance_Customisation_Title);
            Add("appearance", Strings.Menu_Appearance_CustomisationIcon_Title);

            // 模组页
            Add("mods", Strings.Menu_Mods_Presets_MouseCursor_Title);
            Add("mods", Strings.Menu_Mods_Misc_CustomFont_Title);
            Add("mods", Strings.Menu_Mods_Presets_OldCharacterSounds_Title);
            Add("mods", Strings.Menu_Mods_Presets_OldDeathSound_Title);
            Add("mods", Strings.Menu_Mods_Misc_CompatibilitySettings_Title);
            Add("mods", Strings.Menu_Mods_Presets_EmojiType_Title);
            Add("mods", Strings.Menu_Mods_OpenModsFolder_Title);

            // 工具 / 游戏 / 服务器页（Hub 内的 Tab 或具体设置项）
            Add("nettest", Strings.Hub_Tools_Network);
            Add("logs", Strings.Hub_Tools_Logs);
            Add("versions", Strings.Hub_Tools_Versions);
            Add("games", Strings.Hub_Games_QuickLaunch);
            Add("games", Strings.Favorites_Title);
            Add("games", Strings.Shortcut_Title);
            Add("games", Strings.Hub_Games_Shortcuts);
            Add("games", Strings.Hub_Games_Studio);
            Add("servers", Strings.Region_Title);
            Add("servers", Strings.Recent_Title);
        }

        private void ApplySearch(string? text)
        {
            string query = (text ?? "").Trim();

            SearchResultsList.Items.Clear();
            _results.Clear();

            if (query.Length == 0)
            {
                // 清空搜索：只显示核心入口（首页/工坊/性能/游戏/账号/好友/全部设置），老页面继续收起
                foreach (var item in _navItems)
                {
                    string tag = TagOf(item);
                    if (PrimaryNavTags.Contains(tag))
                        item.Visibility = _defaultNavVisibility[item];
                    else
                        item.Visibility = Visibility.Collapsed;
                }

                SearchNoResults.Visibility = Visibility.Collapsed;
                SearchResultsList.Visibility = Visibility.Collapsed;
                RootNavigation.Visibility = Visibility.Visible;
                return;
            }

            // 匹配的页面：标题 / tag / 类名 / 关键词表
            var pages = _navItems.Where(item =>
                item.PageType is not null &&
                IsNavItemAvailable(item) &&
                NavItemMatches(item, query)).ToList();

            // 匹配的设置项：设置项标题包含搜索词；如果所在页面本身没被列出来，也照样显示该设置项
            var settings = _settingIndex
                .Where(x => SettingSearch.Matches(x.Text, query))
                .GroupBy(x => x.PageTag + "|" + x.Text)
                .Select(g => g.First())
                .ToList();

            foreach (var item in pages)
            {
                string tag = TagOf(item);
                // 如果某个具体设置项刚好等于页名或紧挨页名，页项排在前面方便直接跳页
                AddSearchResult(new SearchResultEntry(tag, item.Content?.ToString() ?? "", "", ""));
            }

            foreach (var setting in settings)
            {
                var owner = _navItems.FirstOrDefault(x => String.Equals(TagOf(x), setting.PageTag, StringComparison.OrdinalIgnoreCase));

                // 同名的页项已经存在时不重复列设置项，页项跳转后一样能看到这块区域
                if (pages.Any(p => String.Equals(TagOf(p), setting.PageTag, StringComparison.OrdinalIgnoreCase)
                                   && String.Equals(p.Content?.ToString(), setting.Text, StringComparison.CurrentCultureIgnoreCase)))
                    continue;

                AddSearchResult(new SearchResultEntry(
                    setting.PageTag,
                    setting.Text,
                    owner?.Content?.ToString() ?? "",
                    setting.Text));
            }

            bool any = _results.Count > 0;

            // 搜索时导航让位给结果列表，清空后恢复
            RootNavigation.Visibility = Visibility.Collapsed;
            SearchResultsList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            SearchNoResults.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 导航项的稳定标签：XAML 里显式写的 FrameworkElement.Tag（如 Tag="performance"）。
        /// Wpf.Ui 在 Content 是字符串时会把 PageTag 自动填成 Content 的小写文本（本地化后是
        /// "performance &amp; graphics" 之类），拿它当标签会让首页快捷卡、搜索、侧栏还原全部对不上号，
        /// 所以优先用 Tag，只有没写 Tag 的项才退回 PageTag。
        /// </summary>
        private static string TagOf(Wpf.Ui.Controls.NavigationItem item)
            => item.Tag is string tag && tag.Length > 0 ? tag : item.PageTag ?? "";

        /// <summary>隐藏内部警告页，好友栏启动偏好不影响好友页搜索。</summary>
        private bool IsNavItemAvailable(Wpf.Ui.Controls.NavigationItem item)
        {
            if (item.PageType is null)
                return false;

            string tag = TagOf(item);
            if (tag == "fastflageditorwarning")
                return false;

            return true;
        }

        private void AddSearchResult(SearchResultEntry entry)
        {
            if (String.IsNullOrEmpty(entry.PageTag) || String.IsNullOrEmpty(entry.Title))
                return;

            _results.Add(entry);

            var content = new StackPanel();

            content.Children.Add(new TextBlock
            {
                Text = entry.Title,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            if (!String.IsNullOrEmpty(entry.Subtitle))
            {
                var sub = new TextBlock
                {
                    Text = entry.Subtitle,
                    FontSize = 11,
                    Opacity = 0.6,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
                content.Children.Add(sub);
            }

            SearchResultsList.Items.Add(new ListBoxItem
            {
                Content = content,
                Tag = entry,
                Padding = new Thickness(10, 7, 10, 7),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            });
        }

        private void OnSearchResultSelected(object sender, SelectionChangedEventArgs e)
        {
            // 鼠标点击由 PreviewMouseLeftButtonUp 处理；键盘在列表里选中后再按 Enter 才跳，
            // 不在 SelectionChanged 里跳，避免方向键上下移动时页面乱跳。
        }

        private void OnSearchResultMouseUp(object sender, MouseButtonEventArgs e)
        {
            // 只在点中了某个结果项本体时响应
            DependencyObject? node = e.OriginalSource as DependencyObject;
            while (node is not null and not ListBoxItem)
                node = VisualTreeHelper.GetParent(node);

            if (node is ListBoxItem { Tag: SearchResultEntry entry })
            {
                OpenSearchResult(entry);
                e.Handled = true;
            }
        }

        private void OpenSearchResult(SearchResultEntry entry)
        {
            var item = _navItems.FirstOrDefault(x => String.Equals(TagOf(x), entry.PageTag, StringComparison.OrdinalIgnoreCase));
            if (item?.PageType is null)
                return;

            string highlight = entry.HighlightText;

            // 先清空搜索框恢复左侧导航（会触发 ApplySearch），再切页，最后等页面布局完再滚动高亮
            SearchBox.Text = "";

            // 清一下 SelectedIndex，防止切页后左侧导航高亮停在别的项上
            RootNavigation.SelectedPageIndex = -1;
            if (!Navigate(item.PageType) || RootFrame.Content is FastFlagEditorWarningPage)
                return;

            if (String.IsNullOrEmpty(highlight))
                return;

            // 等 Wpf.Ui 切页动画完成后再找卡片；若在 Hub 内，需要先切到对应 Tab
            var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            int tries = 0;
            bool switchedTab = false;
            timer.Tick += (_, _) =>
            {
                tries++;
                if (!switchedTab)
                {
                    switchedTab = TryHighlightOnCurrentPage(highlight, out bool done);
                    if (done)
                        timer.Stop();
                }
                else
                {
                    // 刚切了 Tab，内容已加载后高亮；最多等 1 秒
                    if (TryHighlightInLoadedContent(highlight) || tries >= 5)
                        timer.Stop();
                }
            };
            timer.Start();
        }

        private bool TryHighlightOnCurrentPage(string targetText, out bool done)
        {
            done = false;
            try
            {
                DependencyObject? root = RootFrame.Content as DependencyObject ?? RootFrame;
                if (root is null)
                    return false;

                if (HighlightInRoot(root, targetText))
                {
                    done = true;
                    return true;
                }

                // 当前页直接没找到目标卡片（多半在 Hub 的另一个 Tab 里）：只在 Tab 标题能匹配时切一次
                foreach (var tabControl in FindVisualChildren<TabControl>(root).ToList())
                {
                    foreach (TabItem tab in tabControl.Items.OfType<TabItem>())
                    {
                        string header = tab.Header?.ToString() ?? "";
                        if (!String.IsNullOrWhiteSpace(header) && SettingSearch.Matches(header, targetText))
                        {
                            tabControl.SelectedItem = tab;
                            return true;
                        }
                    }
                }

                done = true; // 没有更多 Tab 可找，停止重试
                return false;
            }
            catch
            {
                done = true;
                return false;
            }
        }

        private bool TryHighlightInLoadedContent(string targetText)
        {
            try
            {
                DependencyObject? root = RootFrame.Content as DependencyObject ?? RootFrame;
                return root is not null && HighlightInRoot(root, targetText);
            }
            catch
            {
                return true;
            }
        }

        private static bool HighlightInRoot(DependencyObject root, string targetText)
        {
            var cards = FindVisualChildren<OptionControl>(root).ToList();
            var names = cards.Select(c => (string?)c.Header).ToList();
            int idx = SettingSearch.BestMatchIndex(names, targetText);

            if (idx >= 0 && idx < cards.Count)
            {
                var card = cards[idx];
                card.UpdateLayout();
                card.FlashHighlight();
                return true;
            }

            return false;
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is null)
                yield break;

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T typed)
                    yield return typed;

                foreach (T descendant in FindVisualChildren<T>(child))
                    yield return descendant;
            }
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_drawerOpen && e.Key == Key.Escape)
            {
                CollapseFriendsRail_Click(this, e);
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
            {
                // 先把焦点挪走，让还停在输入框里、靠失焦提交的绑定先写回设置
                SaveButton.Focus();

                // 定时器 800ms 才刷新一次，这里马上算一遍，刚改完就按 Ctrl+S 不能失效
                RefreshDirtyState();

                if (SaveButton.IsEnabled && SaveButton.Command?.CanExecute(null) == true)
                    SaveButton.Command.Execute(null);

                e.Handled = true;
            }
        }

        // ── 右上角账号卡 ──────────────────────────────────────────────

        /// <summary>好友开关改了之后重设好友入口，不用重开设置窗口</summary>
        public void RefreshFriendNav()
        {
            bool show = App.Settings.Prop.ShowFriends;
            _narrow = ActualWidth < DrawerThreshold;
            _drawerOpen = false;
            _friendsRailOpen = show;
            // ShowFriends controls auto-expansion, not access to the full page.
            UpdateFriendsRail();
        }

        private string? _shownBlob;
        private long _avatarUserId;
        private bool _loadingAccount;
        private bool _reloadPending;

        private void AccountCard_Click(object sender, MouseButtonEventArgs e)
            => NavigateToTag("accounts");

        /// <summary>换完号让账号卡立刻重读，不用等窗口重新激活</summary>
        public void RefreshAccount()
        {
            _shownBlob = null;
            _avatarUserId = 0;

            // Drop the old account's list and count along with the profile photo.
            if (RootFrame.Content is FriendsPage friends) friends.OnAccountChanged();
            FriendsHost.Children.Clear();
            SetOnlineCount(null);
            UpdateFriendsRail();
            AccountAvatarBrush.ImageSource = null;
            AccountAvatarEllipse.Visibility = Visibility.Collapsed;

            LoadCurrentAccount();
        }

        private static string? SafeReadBlob()
        {
            try
            {
                return RobloxCookies.ReadBlob();
            }
            catch
            {
                return null;
            }
        }

        private async void LoadCurrentAccount()
        {
            const string LOG_IDENT = "MainWindow::LoadCurrentAccount";

            // 正在读的时候又要重读，记一笔，等这一轮完事再补一次。
            // 直接 return 会把「换完号刷新」这个请求吞掉，卡片就停在旧号上
            if (_loadingAccount)
            {
                _reloadPending = true;
                return;
            }

            _loadingAccount = true;

            try
            {
                string? blob = SafeReadBlob();
                _shownBlob = blob;

                // 先拿本地那份顶着。按当前 cookie 对号优先，换号之后 appStorage.json
                // 还是旧的，只有 Accounts.json 能立刻反映过来
                AccountSnapshot? account = CurrentAccount.ReadSaved(blob) ?? CurrentAccount.ReadLocal();

                if (account is not null)
                    ShowAccount(account);

                var (resolved, fromNetwork) = await CurrentAccount.ResolveAsync(blob);

                if (resolved is not null && (fromNetwork || account is null))
                {
                    account = resolved;
                    ShowAccount(account);
                }
                else if (account is null)
                {
                    // 登录态文件都没有，那就是真的没登录
                    SetAccountText(Strings.Dlg_001, Strings.Dlg_002);
                    AccountAvatarBrush.ImageSource = null;
                    AccountAvatarEllipse.Visibility = Visibility.Collapsed;
                }

                if (account is null)
                    return;

                await LoadAvatarAsync(account.UserId, account.Title);
            }
            catch (Exception ex)
            {
                // 走到这儿说明连本地文件都读挂了。卡片保持原样，不要弹窗
                App.Logger.WriteLine(LOG_IDENT, "Failed to load current account");
                App.Logger.WriteException(LOG_IDENT, ex);

                SetAccountText(Strings.Dlg_003, Strings.Dlg_002);
            }
            finally
            {
                _loadingAccount = false;

                if (_reloadPending)
                {
                    _reloadPending = false;
                    LoadCurrentAccount();
                }
            }
        }

        private void ShowAccount(AccountSnapshot account)
        {
            SetAccountText(account.Title, "@" + account.Name);
            AccountCard.ToolTip = String.Format(Strings.Account_Tooltip, account.Title, account.Name);

            // 头像还没下来的这段时间显示首字母，不要留一块空白。
            // 已经有头像就别盖上去，圆形 PNG 的四个角是透明的，会露出来
            if (AccountAvatarBrush.ImageSource is null)
            {
                AccountInitial.Text = String.IsNullOrWhiteSpace(account.Title)
                    ? "?"
                    : account.Title.Substring(0, 1).ToUpperInvariant();
                AccountAvatarEllipse.Visibility = Visibility.Collapsed;
            }
        }

        private void SetAccountText(string title, string subtitle)
        {
            AccountDisplayName.Text = title;
            AccountUserName.Text = subtitle;
        }

        /// <summary>
        /// 头像单独一条路，失败不影响名字。取不到就画个首字母，
        /// 至少不会是一块空白
        /// </summary>
        private async Task LoadAvatarAsync(long userId, string displayName)
        {
            if (userId == 0 || userId == _avatarUserId)
                return;

            try
            {
                string url = $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={userId}&size=150x150&format=Png&isCircular=true";

                // 新号第一次取头像时接口会先返回 Pending，过一会儿才有图。给它一次重试
                string? imageUrl = null;

                for (int attempt = 0; attempt < 2 && String.IsNullOrEmpty(imageUrl); attempt++)
                {
                    if (attempt > 0)
                        await Task.Delay(700);

                    var response = await Http.GetJson<ApiArrayResponse<ThumbnailResponse>>(url);
                    imageUrl = response?.Data?.FirstOrDefault()?.ImageUrl;
                }

                if (String.IsNullOrEmpty(imageUrl))
                {
                    App.Logger.WriteLine("MainWindow::LoadAvatar", $"接口没给图，userId={userId}");
                    return;
                }

                BitmapImage? image = await LoadAvatarAsync(imageUrl!);

                if (image is null)
                    return;

                AccountAvatarBrush.ImageSource = image;
                AccountInitial.Visibility = Visibility.Collapsed;
                AccountAvatarEllipse.Visibility = Visibility.Visible;
                _avatarUserId = userId;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("MainWindow::LoadAvatar", $"头像下载失败，改用首字母：{ex.Message}");

                // 没头像就画个圈里带首字母的，别留白
                AccountAvatarBrush.ImageSource = null;
                AccountInitial.Text = String.IsNullOrWhiteSpace(displayName)
                    ? "?"
                    : displayName.Substring(0, 1).ToUpperInvariant();
                AccountAvatarEllipse.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// 头像走 HttpClient 自己下，不用 BitmapImage 的 UriSource。
        /// 后者用的是 WebRequest，代理和 TLS 那套设置跟 App.HttpClient 不一致，容易下不来。
        /// 图片在 rbxcdn 上，那条链路要强制 IPv4，所以用 App.ImageHttpClient
        /// </summary>
        private static async Task<BitmapImage?> LoadAvatarAsync(string url)
        {
            try
            {
                byte[] bytes = await App.ImageHttpClient.GetByteArrayAsync(url);

                using var stream = new MemoryStream(bytes);

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();

                return image;
            }
            catch (Exception ex)
            {
                // 头像下不下来不是大事，外面会退回首字母
                App.Logger.WriteLine("MainWindow::LoadAvatar", ex.Message);
                return null;
            }
        }

        internal static Size FitWindow(Size work, Size preferred, double savedWidth, double savedHeight, bool migrated = false)
        {
            bool oldDefault = !migrated && savedWidth == 1140 && savedHeight == 736;
            double Fit(double available, double target, double saved, double minimum)
            {
                double limit = Math.Max(1, available - 32);
                double value = !oldDefault && double.IsFinite(saved) && saved > 0 ? saved : target;
                return Math.Min(limit, Math.Max(minimum, value));
            }
            return new Size(Fit(work.Width, preferred.Width, savedWidth, 960), Fit(work.Height, preferred.Height, savedHeight, 640));
        }

        public void LoadState()
        {
            var work = SystemParameters.WorkArea;
            bool secondary = !work.Contains(new Point(_state.Left, _state.Top)) &&
                (_state.Left != 0 || _state.Top != 0) &&
                new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight).Contains(new Point(_state.Left, _state.Top));
            if (secondary)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
                    (int)(_state.Left * dpi.DpiScaleX), (int)(_state.Top * dpi.DpiScaleY))).WorkingArea;
                work = new Rect(screen.X / dpi.DpiScaleX, screen.Y / dpi.DpiScaleY,
                    screen.Width / dpi.DpiScaleX, screen.Height / dpi.DpiScaleY);
            }
            var size = FitWindow(work.Size, new Size(Width, Height), _state.Width, _state.Height, _state.AdaptiveLayout);
            MinWidth = Math.Min(MinWidth, size.Width);
            MinHeight = Math.Min(MinHeight, size.Height);
            Width = size.Width;
            Height = size.Height;

            // 副屏在主屏左边或上边时坐标是负的，所以不能再要求 Left/Top > 0，
            // 改成检查上次的位置是不是还落在当前虚拟桌面范围内
            double left = SystemParameters.VirtualScreenLeft;
            double top = SystemParameters.VirtualScreenTop;
            double right = left + SystemParameters.VirtualScreenWidth;
            double bottom = top + SystemParameters.VirtualScreenHeight;

            bool hasSavedPosition = _state.Left != 0 || _state.Top != 0;
            bool onScreen = _state.Left >= left && _state.Top >= top
                && _state.Left < right - 100 && _state.Top < bottom - 100;

            if (hasSavedPosition && onScreen)
            {
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                Left = Math.Clamp(_state.Left, work.Left, Math.Max(work.Left, work.Right - Width));
                Top = Math.Clamp(_state.Top, work.Top, Math.Max(work.Top, work.Bottom - Height));
            }
        }

        private async void ShowAlreadyRunningSnackbar()
        {
            await Task.Delay(500); // wait for everything to finish loading
            AlreadyRunningSnackbar.Show();
        }

        #region INavigationWindow methods

        public Frame GetFrame() => RootFrame;

        public INavigation GetNavigation() => RootNavigation;

        internal static Type ResolveNavigationTarget(Type pageType, bool showEditorWarning) =>
            showEditorWarning && pageType == typeof(FastFlagEditorPage)
                ? typeof(FastFlagEditorWarningPage)
                : pageType;

        private Type? _editorWarningOrigin;

        internal static Type ResolveEditorWarningReturnTarget(Type? origin) =>
            origin is null || origin == typeof(FastFlagEditorWarningPage) || origin == typeof(FastFlagEditorPage)
                ? typeof(FastFlagsPage)
                : origin;

        internal void ReturnFromEditorWarning() => Navigate(ResolveEditorWarningReturnTarget(_editorWarningOrigin));

        public bool Navigate(Type pageType)
        {
            var target = ResolveNavigationTarget(pageType, App.State.Prop.ShowFFlagEditorWarning);
            var origin = RootFrame.Content?.GetType();
            if (RootFrame.Content is FastFlagProfilesPage profiles && !profiles.CanLeaveProfile())
            {
                BackToAllSettingsBar.Visibility = Visibility.Visible;
                UpdateRailState(origin);
                return false;
            }
            if (!RootNavigation.Navigate(target))
                return false;

            UpdateRailState(target);

            if (target != typeof(FastFlagEditorWarningPage))
                _editorWarningOrigin = null;
            else if (origin != typeof(FastFlagEditorWarningPage))
                _editorWarningOrigin = origin;

            return true;
        }

        public void SetPageService(IPageService pageService) => RootNavigation.PageService = pageService;

        public void ShowWindow() => Show();

        public void CloseWindow() => Close();

        #endregion INavigationWindow methods

        private void WpfUiWindow_Closing(object sender, CancelEventArgs e)
        {
            if (RootFrame.Content is FastFlagProfilesPage profiles && !profiles.CanLeaveProfile())
            {
                e.Cancel = true;
                return;
            }
            // 点标题栏 X 关窗时焦点不会离开输入框，TextBox 默认的「失焦才提交」不会触发，
            // 刚输入的内容会被当成没改过直接丢掉。关之前把所有输入框的绑定强制写回设置
            CommitPendingTextBindings(this);

            // 关之前再比一次，别等定时器那 800ms 的间隔
            RefreshDirtyState();

            if (_isDirty)
            {
                var result = Frontend.ShowMessageBox(Strings.Menu_UnsavedChanges, MessageBoxImage.Warning, MessageBoxButton.YesNo);

                if (result != MessageBoxResult.Yes)
                {
                    // 取消关闭时窗口状态也不该动，等真正关的时候再存
                    e.Cancel = true;
                    return;
                }
            }

            _dirtyTimer.Stop();

            var bounds = RestoreBounds;
            if (!bounds.IsEmpty)
            {
                _state.Width = bounds.Width;
                _state.Height = bounds.Height;
                _state.Top = bounds.Top;
                _state.Left = bounds.Left;
                _state.AdaptiveLayout = true;
            }

            App.State.Save();
        }

        private static void CommitPendingTextBindings(DependencyObject root)
        {
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);

            for (int i = 0; i < count; i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);

                if (child is TextBox box)
                    box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

                CommitPendingTextBindings(child);
            }
        }

        private void WpfUiWindow_Closed(object sender, EventArgs e)
        {
            if (App.LaunchSettings.TestModeFlag.Active)
                LaunchHandler.LaunchRoblox(LaunchMode.Player);
            else
                App.SoftTerminate();
        }
    }
}
