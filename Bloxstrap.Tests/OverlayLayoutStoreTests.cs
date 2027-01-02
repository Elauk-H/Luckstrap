using System.IO;
using System.Text.Json;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class OverlayLayoutStoreTests : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
        private string Layout => Path.Combine(_directory.FullName, "OverlayLayout.json");

        public void Dispose() => _directory.Delete(recursive: true);

        [Fact]
        public void Restart_RestoresEachWindowAndSignedFractionalOffsets()
        {
            var store = new OverlayLayoutStore(Layout);
            Assert.Null(store.Get("Hub"));
            Assert.Empty(_directory.GetFileSystemInfos());

            store.Set("Hub", new(true, false, 100, 0));
            store.Set("Music", new(true, true, -13.25, 4.5));
            store.Set("Browser", new(false, false, 77, -11.75));
            store.Set("Ball", new(true, false, 32, 27));
            store.Set("Clock", new(false, false, 8, 16));
            store.Set("Timer", new(true, true, 35, 72));
            store.Set("Volume", new(true, true, 20, 272));
            Assert.True(store.Save());

            var next = new OverlayLayoutStore(Layout);
            Assert.Equal(new OverlayEntry(true, false, 100, 0), next.Get("Hub"));
            Assert.Equal(new OverlayEntry(true, true, -13.25, 4.5), next.Get("Music"));
            Assert.Equal(new OverlayEntry(false, false, 77, -11.75), next.Get("Browser"));
            Assert.Equal(new OverlayEntry(true, false, 32, 27), next.Get("Ball"));
            Assert.Equal(new OverlayEntry(false, false, 8, 16), next.Get("Clock"));
            Assert.Equal(new OverlayEntry(true, true, 35, 72), next.Get("Timer"));
            Assert.Equal(new OverlayEntry(true, true, 20, 272), next.Get("Volume"));
        }

        [Fact]
        public void DisabledWindow_ClearsLockButKeepsPositionOnReadAndWrite()
        {
            File.WriteAllText(Layout, """{"Timer":{"Enabled":false,"Locked":true,"X":-1,"Y":2}}""");
            var store = new OverlayLayoutStore(Layout);
            Assert.Equal(new OverlayEntry(false, false, -1, 2), store.Get("Timer"));
            store.Set("Timer", new(false, true, 0, -27));
            Assert.Equal(new OverlayEntry(false, false, 0, -27), store.Get("Timer"));
            Assert.True(store.Save());
            Assert.Equal(new OverlayEntry(false, false, 0, -27), new OverlayLayoutStore(Layout).Get("Timer"));
        }

        [Fact]
        public void NonFiniteCoordinates_NeverReplaceUsablePositions()
        {
            var store = new OverlayLayoutStore(Layout);
            store.Set("Clock", new(true, true, 3, 4));
            store.Set("Clock", new(false, false, double.NaN, 0));
            store.Set("Clock", new(false, false, 1, double.PositiveInfinity));
            store.Set("Music", new(true, true, double.NegativeInfinity, 0));
            Assert.True(store.Save());
            var next = new OverlayLayoutStore(Layout);
            Assert.Equal(new OverlayEntry(true, true, 3, 4), next.Get("Clock"));
            Assert.Null(next.Get("Music"));
        }

        [Fact]
        public void UnknownIdsAndNonLayoutFields_AreNotPersisted()
        {
            File.WriteAllText(Layout, """
                {"Other":{"Enabled":true,"Locked":true,"X":1,"Y":2},
                 "Browser":{"Enabled":true,"Locked":false,"X":3,"Y":4,"Url":"private","Account":"private"}}
                """);
            var store = new OverlayLayoutStore(Layout);
            Assert.Null(store.Get("Other"));
            store.Set("browser", new(true, true, 10, 20));
            Assert.Null(store.Get("browser"));
            store.Set("Hub", new(true, false, 0, 0));
            Assert.True(store.Save());
            using var json = JsonDocument.Parse(File.ReadAllBytes(Layout));
            Assert.Equal(2, json.RootElement.EnumerateObject().Count());
            Assert.Equal(4, json.RootElement.GetProperty("Browser").EnumerateObject().Count());
            Assert.Equal(new OverlayEntry(true, false, 3, 4), new OverlayLayoutStore(Layout).Get("Browser"));
        }

        [Theory]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("{\"Music\":null}")]
        [InlineData("{\"Music\":{\"Enabled\":true}}")]
        [InlineData("{\"Music\":{\"Enabled\":true,\"Locked\":false,\"X\":1e999,\"Y\":0}}")]
        public void Corruption_DoesNotBlockStartupOrDestroyOriginal(string damaged)
        {
            File.WriteAllText(Layout, damaged);
            var store = new OverlayLayoutStore(Layout);
            Assert.Null(store.Get("Music"));
            Assert.Equal(damaged, File.ReadAllText(Layout));
            store.Set("Music", new(true, false, 12, 9));
            Assert.True(store.Save());
            Assert.Equal(damaged, File.ReadAllText(Layout + ".corrupt"));
            Assert.Equal(new OverlayEntry(true, false, 12, 9), new OverlayLayoutStore(Layout).Get("Music"));
        }

        [Fact]
        public void InvalidWindow_DoesNotDiscardOtherWindows()
        {
            File.WriteAllText(Layout, """{"Clock":false,"Ball":{"Enabled":true,"Locked":true,"X":9,"Y":2}}""");
            var store = new OverlayLayoutStore(Layout);
            Assert.Null(store.Get("Clock"));
            Assert.Equal(new OverlayEntry(true, true, 9, 2), store.Get("Ball"));
        }

        [Fact]
        public void IndependentWriters_KeepChangesToDifferentWindows()
        {
            var first = new OverlayLayoutStore(Layout);
            var second = new OverlayLayoutStore(Layout);
            first.Set("Music", new(true, false, 12, -5));
            Assert.True(first.Save());
            second.Set("Ball", new(true, true, 8, 16));
            Assert.True(second.Save());
            var next = new OverlayLayoutStore(Layout);
            Assert.Equal(new OverlayEntry(true, false, 12, -5), next.Get("Music"));
            Assert.Equal(new OverlayEntry(true, true, 8, 16), next.Get("Ball"));
        }

        [Fact]
        public void BusyLayout_FailsSafelyAndCanBeRetried()
        {
            File.WriteAllText(Layout, "{}");
            OverlayLayoutStore store;
            using (File.Open(Layout, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                store = new OverlayLayoutStore(Layout);
                store.Set("Clock", new(true, false, 1, 2));
                Assert.False(store.Save());
            }
            Assert.Equal("{}", File.ReadAllText(Layout));
            Assert.Single(_directory.GetFiles());
            Assert.True(store.Save());
            Assert.Equal(new OverlayEntry(true, false, 1, 2), new OverlayLayoutStore(Layout).Get("Clock"));
        }
    }
}
