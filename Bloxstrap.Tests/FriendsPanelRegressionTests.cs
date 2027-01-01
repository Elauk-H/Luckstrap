using Bloxstrap.UI.Elements.Settings.Pages;
using Xunit;

namespace Bloxstrap.Tests;

public class FriendsPanelRegressionTests
{
    [Fact]
    public void EmptyListAndUnavailablePresenceHaveDifferentCounts()
    {
        var empty = FriendsPage.BuildView([], true, "", FriendsPage.SortMode.Status, true);
        Assert.Equal(0, empty.Online);
        Assert.Empty(empty.Sections);

        var timeout = FriendsPage.BuildView([new FriendItem { Rank = 3 }], false, "", FriendsPage.SortMode.Status, true);
        Assert.Null(timeout.Online);
        Assert.Single(timeout.Sections);
    }

    [Fact]
    public void SearchUsesBothNamesWithoutChangingTheOnlineTotal()
    {
        FriendItem[] rows =
        [
            new() { UserId = 1, Title = "Alpha", UserName = "alpha_user", Rank = 0 },
            new() { UserId = 2, Title = "Beta", Rank = 1 },
            new() { UserId = 3, Title = "Gamma", Rank = 2 }
        ];
        var match = FriendsPage.BuildView(rows, true, "USER", FriendsPage.SortMode.Status, true);
        Assert.Equal(2, match.Online);
        Assert.Same(rows[0], Assert.Single(Assert.Single(match.Sections).Members));
        var miss = FriendsPage.BuildView(rows, true, "not found", FriendsPage.SortMode.Status, true);
        Assert.Equal(2, miss.Online);
        Assert.Empty(miss.Sections);
        var cleared = FriendsPage.BuildView(rows, true, "", FriendsPage.SortMode.Status, true);
        Assert.Equal(new long[] { 1, 2, 3 }, cleared.Sections.SelectMany(s => s.Members).Select(i => i.UserId));
    }

    [Fact]
    public void StatusAndNameSortingKeepEqualNamesStableAcrossRefreshes()
    {
        FriendItem[] rows =
        [
            new() { UserId = 4, Title = "Alpha", Rank = 2 },
            new() { UserId = 3, Title = "Zed", Rank = 1 },
            new() { UserId = 2, Title = "Beta", Rank = 0, Game = "Game" },
            new() { UserId = 1, Title = "Beta", Rank = 0, Game = "Game" }
        ];
        var grouped = FriendsPage.BuildView(rows, true, "", FriendsPage.SortMode.Status, true);
        Assert.All(grouped.Sections, section => Assert.Equal(1, section.Columns));
        Assert.Equal(new long[] { 1, 2, 3, 4 }, grouped.Sections.SelectMany(s => s.Members).Select(i => i.UserId));
        var asc = FriendsPage.BuildView(rows, true, "", FriendsPage.SortMode.NameAsc, false);
        Assert.Equal(new long[] { 4, 1, 2, 3 }, Assert.Single(asc.Sections).Members.Select(i => i.UserId));
        var desc = FriendsPage.BuildView(rows, true, "", FriendsPage.SortMode.NameDesc, false);
        Assert.Equal(new long[] { 3, 1, 2, 4 }, Assert.Single(desc.Sections).Members.Select(i => i.UserId));
    }

    [Theory]
    [InlineData("   ", "?")]
    [InlineData("  e\u0301clair", "E\u0301")]
    [InlineData("\U00020000name", "\U00020000")]
    public void InitialKeepsTheWholeFirstTextElement(string title, string expected)
        => Assert.Equal(expected, new FriendItem { Title = title }.Initial);
}
