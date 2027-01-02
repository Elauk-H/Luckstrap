using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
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
        public async Task MiniPlayerFitsAndPreservesSearchAndLocalSettingsAcrossExpansion()
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try
                {
                    // 使用真实控件，不创建窗口、不发搜索请求、不启动解码器。
                    using var music = new OverlayMusicControl();
                    static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var changes = new List<bool>();
                    music.ExpandedChanged += expanded =>
                    {
                        Assert.Equal(expanded, music.IsExpanded);
                        Assert.Equal(expanded ? Visibility.Visible : Visibility.Collapsed, music.SourceBar.Visibility);
                        changes.Add(expanded);
                    };
                    Assert.False(music.IsExpanded);
                    Assert.Equal(Visibility.Collapsed, music.CloudPanel.Visibility);
                    Assert.Equal(Visibility.Collapsed, music.LocalPanel.Visibility);
                    Assert.False(music.ToggleButton.IsEnabled);
                    Assert.False(music.MusicSeek.IsEnabled);
                    Assert.Equal("0:00", music.ElapsedTime.Text);
                    Assert.Equal("--:--", music.TotalTime.Text);
                    Assert.False(string.IsNullOrWhiteSpace(music.MiniTrackTitle.Text));
                    music.MiniTrackTitle.Text = new string('曲', 200);
                    var size = new Size(312, 128);
                    music.Measure(size);
                    music.Arrange(new Rect(size));
                    Assert.True(music.MusicSeek.ActualWidth > 100);
                    Assert.True(music.MusicExpand.ActualWidth >= 30);
                    Assert.True(music.MiniTrackTitle.ActualWidth < size.Width - music.MusicExpand.ActualWidth);
                    Assert.True(music.ToggleButton.TranslatePoint(new Point(0, music.ToggleButton.ActualHeight), music).Y <= size.Height);

                    music.SetExpanded(true);
                    music.SetExpanded(true);
                    Assert.Equal(Visibility.Visible, music.CloudPanel.Visibility);
                    Assert.Equal(Visibility.Visible, music.PlayerPanel.Visibility);
                    Assert.Equal(Visibility.Visible, music.MusicMode.Visibility);
                    var mode = music.MusicMode.Content;
                    Click(music.MusicMode);
                    Assert.NotEqual(mode, music.MusicMode.Content);
                    music.CloudQuery.Text = "星空";
                    Click(music.QueueSource);
                    Assert.Equal(Visibility.Visible, music.QueuePanel.Visibility);
                    Assert.False(music.MusicRemove.IsEnabled);
                    Assert.False(music.ClearButton.IsEnabled);
                    Assert.Equal(Visibility.Visible, music.PlayerPanel.Visibility);
                    var expandedSize = new Size(620, 412);
                    music.Measure(expandedSize);
                    music.Arrange(new Rect(expandedSize));
                    Assert.True(music.MusicQueueList.ActualHeight > 120);
                    Assert.True(music.MusicQueueList.TranslatePoint(new Point(0, music.MusicQueueList.ActualHeight), music).Y
                        <= music.PlayerPanel.TranslatePoint(new Point(), music).Y);
                    Click(music.LocalSource);
                    Assert.Equal(Visibility.Visible, music.LocalPanel.Visibility);
                    Assert.Equal(Visibility.Collapsed, music.QueuePanel.Visibility);
                    music.MusicVolume.Value = 17;
                    Click(music.MuteMusic);
                    Assert.Equal(0d, music.MusicVolume.Value);
                    Click(music.MusicCollapse);
                    Click(music.MuteMusic);
                    Assert.Equal(17d, music.MusicVolume.Value);
                    Assert.Equal(Visibility.Collapsed, music.LocalPanel.Visibility);
                    Assert.Equal(Visibility.Visible, music.MusicExpand.Visibility);
                    Click(music.MusicExpand);
                    Assert.Equal(Visibility.Visible, music.LocalPanel.Visibility);
                    Assert.Equal(17d, music.MusicVolume.Value);
                    Click(music.CloudSource);
                    Assert.Equal("星空", music.CloudQuery.Text);
                    Assert.True(music.CloudSearch.IsEnabled);
                    Assert.Equal(new[] { true, false, true }, changes);
                }
                catch (Exception ex) { done.TrySetException(ex); }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
                done.TrySetResult();
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await done.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }

        [Theory]
        [InlineData(0, "0:00")]
        [InlineData(59.999, "0:59")]
        [InlineData(60, "1:00")]
        [InlineData(3723, "1:02:03")]
        [InlineData(90000, "25:00:00")]
        public void PlayerTimeDoesNotRoundUpOrWrapHours(double seconds, string expected)
        {
            Assert.Equal(expected, OverlayMusicControl.FormatTime(TimeSpan.FromSeconds(seconds)));
        }

        [Theory]
        [InlineData(-1, 90, 0)]
        [InlineData(13.5, 90, 13.5)]
        [InlineData(105, 90, 90)]
        [InlineData(17, 0, 0)]
        public void SeekStaysInsideTheOpenedTrack(double seconds, double length, double expected)
        {
            Assert.Equal(TimeSpan.FromSeconds(expected), OverlayMusicControl.ClampPosition(seconds, TimeSpan.FromSeconds(length)));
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
        public void RepeatOneAndShuffleRespectManualSkipAndDoNotStartAnEmptyQueue()
        {
            _queue.CycleMode();
            Assert.Equal(MusicPlaybackMode.RepeatOne, _queue.Mode);
            _queue.Ended();
            Assert.False(_queue.Playing);
            _queue.Add(Track("a.wav"));
            _queue.Add(Track("b.wav"));
            _queue.Toggle();
            _queue.Ended();
            Assert.True(_queue.Playing);
            Assert.Equal(0, _queue.Index);
            _queue.Move(1);
            Assert.Equal(1, _queue.Index);
            _queue.CycleMode();
            Assert.Equal(MusicPlaybackMode.Shuffle, _queue.Mode);
            _queue.Ended();
            Assert.Equal(0, _queue.Index);
            Assert.True(_queue.Playing);
            _queue.CycleMode();
            Assert.Equal(MusicPlaybackMode.Sequential, _queue.Mode);
        }

        [Fact]
        public void ShufflePreviousRetracesListeningOrderAndSurvivesRemoval()
        {
            foreach (var name in new[] { "a.wav", "b.wav", "c.wav", "d.wav" }) _queue.Add(Track(name));
            _queue.CycleMode();
            _queue.CycleMode();
            _queue.PlayAt(1);
            _queue.PlayAt(3);
            _queue.Move(-1);
            Assert.Equal(1, _queue.Index);
            _queue.Move(1);
            int picked = _queue.Index;
            Assert.NotEqual(1, picked);
            _queue.Move(-1);
            Assert.Equal(1, _queue.Index);
            _queue.Move(1);
            int now = _queue.Index;
            if (now != 0) _queue.RemoveAt(0);
            _queue.Move(-1);
            Assert.Equal("b.wav", Path.GetFileName(_queue.Current));
            _queue.Clear();
            _queue.Add(Track("alone.wav"));
            _queue.Move(-1);
            Assert.Equal(0, _queue.Index);
        }

        [Fact]
        public void LibraryPlayUsesTheSelectedFileEvenWhenQueueOrderDiffers()
        {
            var first = Track("a.wav");
            var second = Track("b.wav");
            _queue.Add(first); _queue.Add(second);
            _queue.Clear();
            Assert.True(_queue.EnqueueFromLibrary(1));
            Assert.True(_queue.PlayFromLibrary(0));
            Assert.Equal(first, _queue.Current);
            Assert.True(_queue.Playing);
            Assert.True(_queue.PlayFromLibrary(1));
            Assert.Equal(second, _queue.Current);
            Assert.Equal(2, _queue.Count);
            File.Delete(first);
            Assert.False(_queue.PlayFromLibrary(0));
            Assert.Equal(second, _queue.Current);
        }

        [Fact]
        public void RemovingTracksKeepsTheCurrentSongAndClearingQueuePreservesLibrary()
        {
            string a = Track("a.wav"), b = Track("b.wav"), c = Track("c.wav");
            _queue.Add(a);
            _queue.Add(b);
            _queue.Add(c);
            _queue.PlayAt(1);
            Assert.True(_queue.Playing);
            _queue.RemoveAt(0);
            Assert.Equal(b, _queue.Current);
            Assert.Equal(0, _queue.Index);
            _queue.RemoveAt(0);
            Assert.Equal(c, _queue.Current);
            Assert.True(_queue.Playing);
            _queue.RemoveAt(0);
            Assert.False(_queue.Playing);
            Assert.Null(_queue.Current);
            Assert.True(_queue.EnqueueFromLibrary(1));
            Assert.Equal(b, _queue.Current);
            _queue.Clear();
            Assert.Equal(new[] { "a", "b", "c" }, _queue.LibraryTitles);
            File.Delete(b);
            Assert.False(_queue.EnqueueFromLibrary(1));
            Assert.Empty(_queue.Titles);
            _queue.Clear(forgetLibrary: true);
            Assert.Empty(_queue.LibraryTitles);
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
