using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloxstrap.Integrations;
using Bloxstrap.UI.Elements.Settings.Pages;
using Xunit;

namespace Bloxstrap.Tests;

public class FriendsPanelRegressionTests
{
    [Theory]
    [InlineData("""{"id":9000000001}""", "#9000000001")]
    [InlineData("""{"id":42,"name":null,"displayName":"  "}""", "#42")]
    [InlineData("""{"id":42,"name":"  alpha_user ","displayName":null}""", "alpha_user")]
    [InlineData("""{"id":42,"name":"alpha_user","displayName":"\u200b\u200d\ufeff"}""", "alpha_user")]
    [InlineData("""{"id":42,"name":"alpha_user","displayName":"  Alpha  "}""", "Alpha")]
    public void MissingOrBlankNamesNeverProduceAnEmptyTitle(string json, string expected)
    {
        var friend = System.Text.Json.JsonSerializer.Deserialize<FriendEntry>(json)!;
        Assert.Equal(expected, friend.Title);
    }

    [Fact]
    public void PageItemsAndProfileDataMatchByIdAcrossKeyCasing()
    {
        var list = FriendsService.ParseFriendList("""{"PageItems":[{"Id":42,"Name":"alpha_user"}]}""")!;
        var profile = FriendsService.ParseFriendList("""{"data":[{"id":42,"displayName":"Alpha"}]}""")!;
        FriendsService.FillMissingNames(list.Items, profile.Items);
        var friend = Assert.Single(list.Items);
        Assert.Equal(42L, friend.Id);
        Assert.Equal("alpha_user", friend.Name);
        Assert.Equal("Alpha", friend.Title);
    }

    [Fact]
    public void PartialAndDuplicateProfilesFillOnlyMissingFieldsById()
    {
        FriendEntry[] friends =
        [
            new() { Id = 1, Name = "alpha_user" },
            new() { Id = 2, DisplayName = "Beta" },
            new() { Id = 1 },
            new() { Id = 3 }
        ];
        Assert.All(friends, f => Assert.True(f.NeedsNames));
        FriendsService.FillMissingNames(friends,
        [
            new() { Id = 2, Name = " beta_user ", DisplayName = "  " },
            new() { Id = 1, DisplayName = " Alpha " },
            new() { Id = 1, Name = "other_user" },
            new() { Id = 4, Name = "not_in_list" }
        ]);
        Assert.Equal(new[] { "Alpha", "Beta", "Alpha", "#3" }, friends.Select(x => x.Title));
        Assert.Equal(new[] { "alpha_user", "beta_user", "other_user", "" }, friends.Select(x => x.Name));
        Assert.All(friends.Take(3), f => Assert.False(f.NeedsNames));
        Assert.True(friends[3].NeedsNames);
    }

    [Fact]
    public async Task CompactRowKeepsItsBoundNameDuringRefreshAndLongJoinLabels()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                // 不挂到窗口，不触发 Loaded；只测生产页面的模板、绑定和布局。
                var styles = (ResourceDictionary)Application.LoadComponent(new Uri("/Luckstrap;component/UI/Style/Shell.xaml", UriKind.Relative));
                var page = new FriendsPage(compact: true, resources: styles);
                // 只替代依赖全局 Wpf.Ui 主题的外壳，内容仍是编译后的真实页面。
                page.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
                    <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Page">
                        <ContentPresenter Content="{TemplateBinding Content}" />
                    </ControlTemplate>
                    """);
                var size = new Size(240, 400); // 260 的侧栏扣除边框和滚动条
                var presence = new Dictionary<long, FriendPresence>
                {
                    [42] = new() { UserId = 42, PresenceType = 2, PlaceId = 123, LastLocation = "Sample game" }
                };
                void Layout()
                {
                    page.Measure(size);
                    page.Arrange(new Rect(size));
                    page.Dispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(page.UpdateLayout));
                }
                void CheckName(FriendEntry entry, string expected)
                {
                    page.PublishList([entry], presence);
                    Layout();
                    var join = Assert.Single(Descendants<Button>(page), b => b.Tag is FriendItem);
                    Assert.Equal(Visibility.Visible, join.Visibility);
                    join.Content = new string('W', 50);
                    Layout();
                    var name = Assert.Single(Descendants<TextBlock>(page), t => t.DataContext is FriendItem && t.Text == expected);
                    Assert.Equal(Visibility.Visible, name.Visibility);
                    Assert.True(name.ActualWidth >= 75 && name.ActualHeight > 0, $"{expected}: {name.RenderSize}");
                    Assert.True(name.TranslatePoint(new Point(name.ActualWidth, 0), page).X <= join.TranslatePoint(new Point(), page).X);
                    Assert.False(page.IsLoaded);
                }

                CheckName(new() { Id = 42 }, "#42");
                CheckName(new() { Id = 42, Name = "alpha_user", DisplayName = "Alpha" }, "Alpha");
                page.CompactSearchBox.Text = "no match";
                Assert.Empty(page.SectionList.Items);
                page.CompactSearchBox.Text = "USER";
                CheckName(new() { Id = 42 }, "Alpha");
                CheckName(new() { Id = 42, DisplayName = "Updated" }, "Updated");
                page.CompactSearchBox.Clear();
                page.ResetList();
                CheckName(new() { Id = 42 }, "#42");
                done.SetResult();
            }
            catch (Exception ex) { done.SetException(ex); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }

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
