using System.IO;
using Bloxstrap.UI.Elements.Dialogs;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class OverlayMusicTests : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
        private readonly OverlayMusicQueue _queue = new();

        public void Dispose() => _folder.Delete(recursive: true);

        private string Track(string name)
        {
            string path = Path.Combine(_folder.FullName, name);
            // 仅使用文件头，不生成音频，也不调用系统解码器。
            File.WriteAllBytes(path, "RIFF\0\0\0\0WAVE"u8.ToArray());
            return path;
        }

        [Fact]
        public void AddingDoesNotStartPlaybackOrInterruptCurrentTrack()
        {
            string first = Track("一 #1.WAV");
            Assert.True(_queue.Add(first));
            Assert.False(_queue.Playing);
            _queue.Toggle();
            Assert.True(_queue.Add(Track("two.wav")));
            Assert.True(_queue.Playing);
            Assert.Equal(first, _queue.Current);
            Assert.Equal(2, _queue.Count);
        }

        [Fact]
        public void QueueSelectionTracksTheChosenSongWithoutAutoplay()
        {
            _queue.Add(Track("first.wav"));
            _queue.Add(Track("second.wav"));
            Assert.Equal(new[] { "first", "second" }, _queue.Titles);
            _queue.Select(1);
            Assert.Equal("second.wav", Path.GetFileName(_queue.Current));
            Assert.False(_queue.Playing);
            _queue.Select(10);
            Assert.Equal(1, _queue.Index);
            _queue.Clear();
            Assert.Empty(_queue.Titles);
        }

        [Fact]
        public void ManualNavigationWrapsWithoutStartingPausedMusic()
        {
            string first = Track("a.wav"), second = Track("b.wav");
            _queue.Add(first);
            _queue.Add(second);
            _queue.Move(-1);
            Assert.Equal(second, _queue.Current);
            Assert.False(_queue.Playing);
            _queue.Toggle();
            _queue.Move(1);
            Assert.Equal(first, _queue.Current);
            Assert.True(_queue.Playing);
            _queue.Toggle();
            _queue.Move(1);
            Assert.False(_queue.Playing);
        }

        [Fact]
        public void NaturalEndAdvancesOnceAndStopsAtTheEndOfQueue()
        {
            string first = Track("a.wav"), second = Track("b.wav");
            _queue.Add(first);
            _queue.Add(second);
            _queue.Toggle();
            _queue.Ended();
            Assert.Equal(second, _queue.Current);
            Assert.True(_queue.Playing);
            _queue.Ended();
            Assert.False(_queue.Playing);
            Assert.Equal(first, _queue.Current);
        }

        [Fact]
        public void MissingTrackStopsWithoutRetryLoopAndAllowsManualRecovery()
        {
            string missing = Track("removed.wav"), next = Track("next.wav");
            _queue.Add(missing);
            _queue.Add(next);
            File.Delete(missing);
            _queue.Toggle();
            Assert.False(_queue.Playing);
            Assert.True(_queue.Failed);
            Assert.Equal(missing, _queue.Current);
            _queue.Move(1);
            Assert.False(_queue.Failed);
            Assert.False(_queue.Playing);
            _queue.Toggle();
            Assert.True(_queue.Playing);
            Assert.Equal(next, _queue.Current);
        }

        [Fact]
        public void DecoderFailureIsRetryableAndClearingForgetsEverything()
        {
            _queue.Add(Track("a.wav"));
            _queue.Toggle();
            _queue.Fail();
            Assert.True(_queue.Failed);
            Assert.False(_queue.Playing);
            _queue.Toggle();
            Assert.True(_queue.Playing);
            Assert.False(_queue.Failed);
            _queue.Clear();
            _queue.Ended();
            _queue.Fail();
            _queue.Move(-1);
            _queue.Toggle();
            Assert.Null(_queue.Current);
            Assert.Equal(0, _queue.Count);
            Assert.False(_queue.Playing);
            Assert.False(_queue.Failed);
        }

        [Fact]
        public void ReplacedOrDisguisedPlaylistsAreNotPlayed()
        {
            string path = Track("renamed.wav");
            _queue.Add(path);
            File.WriteAllText(path, "#EXTM3U\nhttps://example.invalid/song.mp3");
            _queue.Toggle();
            Assert.True(_queue.Failed);
            Assert.False(_queue.Playing);
            Assert.False(_queue.Add(path));
            Assert.False(_queue.Add(Track("playlist.m3u")));
            Assert.Equal(1, _queue.Count);
        }

        [Theory]
        [InlineData("")]
        [InlineData("music.wav")]
        [InlineData("file:///C:/music.wav")]
        [InlineData("https://example.invalid/song.mp3")]
        [InlineData(@"\\example.invalid\music\song.wav")]
        [InlineData(@"\\?\UNC\example.invalid\music\song.wav")]
        [InlineData(@"C:\song.txt:stream.wav")]
        public void OnlyAbsoluteLocalFilesCanEnterQueue(string path)
        {
            Assert.False(_queue.Add(path));
            Assert.Null(_queue.Current);
        }
    }
}
