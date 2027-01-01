using Bloxstrap.UI.Elements.Settings.Pages;
using Xunit;

namespace Bloxstrap.Tests;

public class SettingsPanelTests
{
    [Theory]
    [InlineData("general", " 529  HOSTS ", typeof(NetworkTestPage))]
    [InlineData("appearance", "FFPROFILES", typeof(FastFlagProfilesPage))]
    [InlineData("update", "fastflageditor", typeof(FastFlagEditorPage))]
    public void Search_FindsAdvancedPagesAcrossCategories(string category, string query, Type expected)
    {
        var result = Assert.Single(AllSettingsPage.AllEntries.Where(e => e.Matches(category, query)));
        Assert.Equal(expected, result.PageType);
    }

    [Fact]
    public void ClearingSearch_RestoresOnlySelectedCategory()
    {
        var results = AllSettingsPage.AllEntries.Where(e => e.Matches("general", " \t "));
        Assert.Equal(new[] { typeof(BehaviourPage), typeof(BloxstrapPage) }.OrderBy(t => t.Name),
            results.Select(e => e.PageType).OrderBy(t => t.Name));
    }

    [Fact]
    public void EveryAdvancedPage_HasAnExplanationAndOneRoute()
    {
        var pages = AllSettingsPage.AllEntries;
        Assert.All(pages, page => Assert.False(string.IsNullOrWhiteSpace(page.Desc)));
        Assert.All(pages.GroupBy(p => p.Tag), group => Assert.Single(group));
        Assert.All(pages.GroupBy(p => p.PageType), group => Assert.Single(group));
        Assert.Contains(pages, e => e.Matches("game", " ") && e.PageType == typeof(FastFlagProfilesPage));
        Assert.Contains(pages, e => e.Matches("about", "") && e.PageType == typeof(LogsPage));
        Assert.DoesNotContain(pages, e => e.Matches("about", "529 unrelated-search-term"));
    }
}
