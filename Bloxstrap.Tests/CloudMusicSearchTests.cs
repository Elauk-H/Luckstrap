using System.Text.Json;
using Bloxstrap.Integrations;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class CloudMusicSearchTests
    {
        [Fact]
        public void SearchEscapesTheWholeKeywordWithoutChangingTheEndpointOrOptions()
        {
            const string keyword = "  星 &type=2#/+  ";
            const string escaped = "%E6%98%9F%20%26type%3D2%23%2F%2B";
            Assert.Equal($"https://music.163.com/api/search/get/web?s={escaped}&type=1&limit=12&offset=0",
                CloudMusicSearch.RequestUri(keyword).AbsoluteUri);
            Assert.Equal($"https://music.163.com/#/search/m/?s={escaped}&type=1",
                CloudMusicSearch.WebSearchUri(keyword).AbsoluteUri);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" \t\r\n　")]
        public void BlankKeywordsAreRejectedBeforeBuildingEitherUri(string keyword)
        {
            Assert.Throws<ArgumentException>(() => CloudMusicSearch.RequestUri(keyword));
            Assert.Throws<ArgumentException>(() => CloudMusicSearch.WebSearchUri(keyword));
        }

        [Fact]
        public void ParsesMetadataAndBuildsAnOfficialSongPageFromTheNumericIdOnly()
        {
            const string json = """
                {"code":200,"result":{"songs":[{
                    "id":4567890123,"name":"  晨光  ","duration":193879,
                    "artists":[{"name":"甲"},null,{"name":" "},{"name":"乙"}],
                    "album":{"name":"春日"},"url":"https://example.invalid/"
                }]}}
                """;
            var song = Assert.Single(CloudMusicSearch.Parse(json));
            Assert.Equal("晨光", song.Title);
            Assert.Equal("甲 / 乙", song.Artists);
            Assert.Equal("春日", song.Album);
            Assert.Equal("3:13", song.Duration);
            Assert.Equal("https://music.163.com/#/song?id=4567890123", song.Page.AbsoluteUri);
        }

        [Fact]
        public void KeepsFirstValidEntryPerPositiveIdInServiceOrder()
        {
            const string json = """
                {"code":200,"result":{"songs":[
                    null, {"id":0,"name":"零"}, {"id":-5,"name":"负"},
                    {"id":"4&x=1","name":"无效"}, {"id":2,"name":"  "},
                    {"id":2,"name":"同名","duration":-1}, {"id":2,"name":"重复"},
                    {"id":1,"name":"同名","duration":3723000}
                ]}}
                """;
            var songs = CloudMusicSearch.Parse(json);
            Assert.Equal(new long[] { 2, 1 }, songs.Select(s => s.Id));
            Assert.Equal("同名", songs[0].Title);
            Assert.Equal("—", songs[0].Artists);
            Assert.Equal("—", songs[0].Duration);
            Assert.Equal("62:03", songs[1].Duration);
        }

        [Fact]
        public void LimitsResultsEvenWhenTheServiceIgnoresTheRequestedPageSize()
        {
            var json = JsonSerializer.Serialize(new { code = 200, result = new {
                songs = Enumerable.Range(1, 17).Select(id => new { id, name = "示例" })
            } });
            Assert.Equal(Enumerable.Range(1, 12), CloudMusicSearch.Parse(json).Select(s => (int)s.Id));
        }

        [Theory]
        [InlineData("{\"code\":200,\"result\":{\"songs\":[]}}")]
        [InlineData("{\"code\":200,\"result\":{\"songCount\":0}}")]
        public void AcceptsAnExplicitlyEmptyResult(string json) => Assert.Empty(CloudMusicSearch.Parse(json));

        [Theory]
        [InlineData("not json")]
        [InlineData("null")]
        [InlineData("{\"code\":403,\"result\":{\"songs\":[]}}")]
        [InlineData("{\"code\":200}")]
        [InlineData("{\"code\":200,\"result\":{\"songs\":{}}}")]
        [InlineData("{\"code\":200,\"result\":{\"songs\":[{\"id\":-1,\"name\":\"invalid\"}]}}")]
        public void ServiceErrorsAndBrokenPayloadsAreNotReportedAsNoMatches(string json)
        {
            Assert.ThrowsAny<JsonException>(() => CloudMusicSearch.Parse(json));
        }
    }
}
