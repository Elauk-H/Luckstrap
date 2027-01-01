using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 「全部设置」页：把原来侧栏堆在一起的页面按三组归类展示，点击进入原页面；
    /// 页内搜索框支持按标题过滤卡片。
    /// </summary>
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

        public AllSettingsPage()
        {
            InitializeComponent();
            Loaded += (_, _) => Rebuild();
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => Rebuild();

        private void Rebuild()
        {
            CardsContainer.Children.Clear();
            string q = (FilterBox.Text ?? "").Trim().ToLowerInvariant();

            foreach (var groupKey in new[] { "launcher", "game" })
            {
                var items = AllEntries.Where(e =>
                    e.Group == groupKey &&
                    (q.Length == 0 || e.Title.ToLowerInvariant().Contains(q) || e.Desc.ToLowerInvariant().Contains(q) || e.Tag.Contains(q)))
                    .ToList();

                if (items.Count == 0)
                    continue;

                string groupTitle = groupKey == "launcher" ? Strings.AllSettings_Section_Launcher : Strings.AllSettings_Section_Gameplay;
                CardsContainer.Children.Add(new TextBlock
                {
                    Text = groupTitle,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 14, 0, 8)
                });

                foreach (var entry in items)
                {
                    var card = new Button
                    {
                        Style = (Style)FindResource("LsGhostButton"),
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Margin = new Thickness(0, 0, 0, 8),
                        Padding = new Thickness(14, 10, 14, 10),
                        Tag = entry.PageType
                    };

                    var row = new Grid();
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var icon = new Wpf.Ui.Controls.SymbolIcon
                    {
                        Symbol = (Wpf.Ui.Common.SymbolRegular)Enum.Parse(typeof(Wpf.Ui.Common.SymbolRegular), entry.Icon),
                        FontSize = 20,
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = (Brush)FindResource("SystemAccentColorPrimaryBrush")
                    };
                    Grid.SetColumn(icon, 0);
                    row.Children.Add(icon);

                    var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new TextBlock { Text = entry.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
                    sp.Children.Add(new TextBlock
                    {
                        Text = entry.Desc,
                        FontSize = 12,
                        Margin = new Thickness(0, 2, 0, 0),
                        Foreground = (Brush)FindResource("LsText2")
                    });
                    Grid.SetColumn(sp, 1);
                    row.Children.Add(sp);

                    card.Content = row;
                    card.Click += Card_Click;
                    CardsContainer.Children.Add(card);
                }
            }
        }

        private void Card_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: Type t })
                (Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(t);
        }
    }
}
