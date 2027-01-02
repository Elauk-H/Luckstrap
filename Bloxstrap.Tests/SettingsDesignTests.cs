using System.IO;
using System.Xml.Linq;
using Bloxstrap.UI.Elements.Settings.Pages;
using Xunit;

namespace Bloxstrap.Tests;

public class SettingsDesignTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XElement Load(string path)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "Bloxstrap", "Bloxstrap.csproj")))
            folder = folder.Parent;
        Assert.NotNull(folder);
        return XElement.Load(Path.Combine(folder.FullName, "Bloxstrap", "UI", "Elements", path));
    }

    [Fact]
    public void OptionContent_WrapsBesideHelpAndUsesThemeBrushes()
    {
        var option = Load("Controls/OptionControl.xaml");
        XElement Part(string name) => option.Descendants().Single(e => (string?)e.Attribute(Xaml + "Name") == name);
        var header = Part("HeaderText");
        Assert.Equal("Wrap", (string?)header.Attribute("TextWrapping"));
        // Auto 会按无限宽测量标题，把帮助链接挤出视口。
        var firstColumn = header.Parent!.Descendants().First(e => e.Name.LocalName == "ColumnDefinition");
        Assert.Equal("*", (string?)firstColumn.Attribute("Width"));
        Assert.Equal("Wrap", (string?)Part("DescriptionText").Attribute("TextWrapping"));
        Assert.Equal("{DynamicResource LsText2}", (string?)Part("DescriptionText").Attribute("Foreground"));
        Assert.Equal("{DynamicResource LsCardBg}", (string?)Part("CardBorder").Attribute("Background"));
    }

    [Fact]
    public void SettingsRoutes_KeepSearchAndLaunchControlsDiscoverable()
    {
        var home = Load("Settings/Pages/AllSettingsPage.xaml");
        Assert.Contains(home.Descendants(), e => (string?)e.Attribute("AutomationProperties.AutomationId") == "FilterBox");
        var launch = Load("Settings/Pages/BehaviourPage.xaml");
        var toggle = Assert.Single(launch.Descendants().Where(e => (string?)e.Attribute("AutomationProperties.AutomationId") == "BehaviourConfirmLaunch"));
        Assert.Equal("ToggleSwitch", toggle.Name.LocalName);
        Assert.Contains("ConfirmLaunches", (string?)toggle.Attribute("IsChecked"));
    }

    [Fact]
    public void AdvancedPagesAndEmbeddedTools_AvoidLegacyLowContrastText()
    {
        var pages = AllSettingsPage.AllEntries.Select(e => e.PageType.Name).Where(n => n != nameof(FriendsPage));
        foreach (var page in pages)
        {
            var root = Load($"Settings/Pages/{page}.xaml");
            CheckText(root);
            foreach (var frame in root.Descendants().Where(e => e.Name.LocalName == "Frame"))
                CheckText(Load("Settings/Pages/" + Path.GetFileName((string?)frame.Attribute("Source"))));
        }

        static void CheckText(XElement root) => Assert.DoesNotContain(root.Descendants().Attributes(),
            a => a.Value.Contains("TextFillColorTertiaryBrush", StringComparison.Ordinal));
    }
}
