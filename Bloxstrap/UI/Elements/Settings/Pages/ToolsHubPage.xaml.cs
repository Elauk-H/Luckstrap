namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// 工具箱：网络诊断、配置导入、版本清理与日志入口集中成列表，点按钮进对应原页面
    /// </summary>
    public partial class ToolsHubPage
    {
        public ToolsHubPage()
        {
            InitializeComponent();
        }

        private void OpenHub_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (sender is not System.Windows.FrameworkElement { Tag: string value } || System.Windows.Window.GetWindow(this) is not MainWindow owner) return;
            var parts = value.Split(':');
            if (parts.Length != 2 || !Int32.TryParse(parts[1], out int tab)) return;
            owner.ShowHub(parts[0], tab);
        }

        private void OpenNetworkTest_Click(object sender, System.Windows.RoutedEventArgs e)
            => (System.Windows.Window.GetWindow(this) as MainWindow)?.NavigateToTag("nettest");

        private void OpenVersions_Click(object sender, System.Windows.RoutedEventArgs e)
            => (System.Windows.Window.GetWindow(this) as MainWindow)?.NavigateToTag("versions");

        private void OpenLogs_Click(object sender, System.Windows.RoutedEventArgs e)
            => (System.Windows.Window.GetWindow(this) as MainWindow)?.NavigateToTag("logs");

        private void OpenImport_Click(object sender, System.Windows.RoutedEventArgs e)
            => (System.Windows.Window.GetWindow(this) as MainWindow)?.OpenLegacyPage(typeof(BloxstrapPage));
    }
}
