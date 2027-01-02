using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using Bloxstrap.Integrations;
using Microsoft.Win32;

namespace Bloxstrap.UI.Elements.Dialogs
{
    public partial class OverlayMusicControl : UserControl, IDisposable
    {
        internal event Action<Uri>? OpenInBrowser;
        internal event Action<bool>? ExpandedChanged;
        internal bool IsExpanded { get; private set; }

        private readonly DispatcherTimer _progress = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        private TimeSpan _duration;
        private double _lastAudible = 50;
        private bool _syncingSeek, _dragging, _opened;
        private Button _source;
        private CancellationTokenSource? _search;
        private readonly OverlayMusicQueue _queue = new();
        private MediaPlayer? _player;
        private bool _disposed;

        private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

        public OverlayMusicControl()
        {
            InitializeComponent();
            CloudSource.Content = Local("网易云音乐", "NetEase Music");
            _source = CloudSource;
            LocalSource.Content = Local("本地曲库", "Local library");
            QueueSource.Content = Local("播放队列", "Queue");
            MusicRemove.Content = Local("移出队列", "Remove");
            EnqueueButton.Content = Local("加入队列", "Add to queue");
            PlayLibraryButton.Content = Local("播放", "Play");
            BrowseLocal.Content = Local("打开本地曲库", "Open local library");
            SearchHeadline.Text = Local("想听什么？", "What would you like to hear?");
            UpdateMuteButton();
            LibraryHint.Text = Local("添加本地歌曲，自动加入队列", "Import local tracks to add them to the queue");
            LabelControl(MusicLibraryList, Local("本地曲库", "Local library"));
            UpdateMode();
            CloudSearch.Content = Local("搜索", "Search");
            WebSearch.Content = Local("在网易云网页版搜索", "Search on NetEase Music");
            QueryHint.Text = Local("搜索歌曲或歌手", "Search by song or artist");
            LabelControl(CloudQuery, QueryHint.Text);
            AutomationProperties.SetName(CloudResults, Local("搜索结果，按回车打开歌曲网页", "Results. Press Enter to open the song page."));
            CloudQuery.TextChanged += (_, _) => ResetSearch();
            CloudPanel.IsVisibleChanged += (_, _) =>
            {
                if (!CloudPanel.IsVisible && _search is not null) ResetSearch();
            };
            ResetSearch();

            AddLabel.Text = Local("添加", "Add");
            QueueHint.Text = Local("队列为空，请从本地曲库添加歌曲", "Queue empty. Add songs from your local library.");
            PlaylistTitle.Text = Local("已导入的歌曲", "Imported tracks");
            LabelControl(MusicQueueList, Local("播放队列，按回车播放", "Queue. Press Enter to play."));
            LabelControl(AddButton, Local("添加本地音乐文件", "Add local music files"));
            LabelControl(ClearButton, Local("清空播放列表", "Clear queue"));
            LabelControl(PreviousButton, Local("上一首", "Previous track"));
            LabelControl(NextButton, Local("下一首", "Next track"));
            LabelControl(MusicVolume, Local("音乐音量", "Music volume"));
            LabelControl(MusicSeek, Local("播放进度（秒）", "Playback position (seconds)"));
            LabelControl(MusicExpand, Local("搜索歌曲或添加本地音乐", "Search or add local music"));
            LabelControl(MusicCollapse, Local("收起到迷你播放器", "Back to mini player"));
            MusicSeek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(SeekStarted), true);
            MusicSeek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(SeekCompleted), true);
            _progress.Tick += ProgressTick;
            PlayerPanel.IsVisibleChanged += (_, _) => UpdateProgress();
            Refresh();
        }

        private void Expansion_Click(object sender, RoutedEventArgs e) => SetExpanded(sender == MusicExpand);

        internal void SetExpanded(bool expanded)
        {
            if (_disposed || IsExpanded == expanded) return;
            IsExpanded = expanded;
            SourceBar.Visibility = MusicMode.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            MusicExpand.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            UpdatePanels();
            ExpandedChanged?.Invoke(expanded);
            if (!expanded) MusicExpand.Focus();
            else if (_source == LocalSource) AddButton.Focus();
            else if (_source == QueueSource) MusicQueueList.Focus();
            else CloudQuery.Focus();
        }

        private void Source_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed || !IsExpanded) return;
            _source = sender == BrowseLocal ? LocalSource : (Button)sender;
            UpdatePanels();
            if (_source == CloudSource) CloudQuery.Focus();
        }

        private void UpdatePanels()
        {
            CloudSource.Tag = _source == CloudSource ? "Active" : null;
            LocalSource.Tag = _source == LocalSource ? "Active" : null;
            QueueSource.Tag = _source == QueueSource ? "Active" : null;
            CloudPanel.Visibility = IsExpanded && _source == CloudSource ? Visibility.Visible : Visibility.Collapsed;
            LocalPanel.Visibility = IsExpanded && _source == LocalSource ? Visibility.Visible : Visibility.Collapsed;
            QueuePanel.Visibility = IsExpanded && _source == QueueSource ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Mode_Click(object sender, RoutedEventArgs e)
        {
            _queue.CycleMode();
            UpdateMode();
        }

        private void UpdateMode()
        {
            var name = _queue.Mode switch
            {
                MusicPlaybackMode.RepeatOne => Local("单曲循环", "Repeat one"),
                MusicPlaybackMode.Shuffle => Local("随机播放", "Shuffle"),
                _ => Local("顺序播放", "In order")
            };
            MusicMode.Content = name;
            LabelControl(MusicMode, Local("切换播放模式：", "Change playback mode: ") + name);
        }

        private void ShowNotice(string text, bool offerWebSearch = false)
        {
            CloudResults.ItemsSource = null;
            SearchNotice.Visibility = Visibility.Visible;
            SearchStatus.Text = text;
            WebSearch.Visibility = offerWebSearch ? Visibility.Visible : Visibility.Collapsed;
            var idle = !offerWebSearch && string.IsNullOrWhiteSpace(CloudQuery.Text);
            BrowseLocal.Visibility = SearchHeadline.Visibility = SearchArt.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ResetSearch()
        {
            var previous = _search;
            _search = null;
            previous?.Cancel();
            QueryHint.Visibility = CloudQuery.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            CloudSearch.IsEnabled = !string.IsNullOrWhiteSpace(CloudQuery.Text);
            ShowNotice(CloudSearch.IsEnabled ? Local("按回车搜索，点击结果打开网易云歌曲页。", "Press Enter to search. Results open on NetEase.")
                : Local("搜索网易云歌曲，或直接播放本地音乐。", "Search NetEase or play music from your device."));
        }

        private async void Query_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!e.IsRepeat) await SearchAsync();
        }

        private async void Search_Click(object sender, RoutedEventArgs e) => await SearchAsync();

        private async Task SearchAsync()
        {
            if (_disposed || !CloudPanel.IsVisible || !CloudSearch.IsEnabled) return;
            using var request = new CancellationTokenSource();
            _search = request;
            CloudSearch.IsEnabled = false;
            ShowNotice(Local("正在搜索…", "Searching…"));
            try
            {
                var songs = await CloudMusicSearch.SearchAsync(CloudQuery.Text, request.Token);
                if (_search != request) return;
                if (songs.Count == 0)
                {
                    ShowNotice(Local("没找到歌曲，试试其他关键词。", "No songs found. Try another keyword."), true);
                    return;
                }
                SearchNotice.Visibility = Visibility.Collapsed;
                CloudResults.ItemsSource = songs;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
            {
                if (_search == request)
                    ShowNotice(Local("搜索失败，请重试或改用网页版。", "Search failed. Retry or search on the web."), true);
            }
            finally
            {
                // 旧请求结束时，不能覆盖新搜索的状态。
                if (_search == request)
                {
                    _search = null;
                    CloudSearch.IsEnabled = true;
                }
            }
        }

        private void Result_Click(object sender, MouseButtonEventArgs e)
        {
            if (!_disposed && e.OriginalSource is DependencyObject target &&
                ItemsControl.ContainerFromElement(CloudResults, target) is ListBoxItem { Content: CloudSong song, IsSelected: true })
                OpenInBrowser?.Invoke(song.Page);
        }

        private void Result_KeyDown(object sender, KeyEventArgs e)
        {
            if (_disposed || e.Key != Key.Enter || CloudResults.SelectedItem is not CloudSong song) return;
            e.Handled = true;
            if (!e.IsRepeat) OpenInBrowser?.Invoke(song.Page);
        }

        private void WebSearch_Click(object sender, RoutedEventArgs e)
        {
            if (!_disposed && !string.IsNullOrWhiteSpace(CloudQuery.Text))
                OpenInBrowser?.Invoke(CloudMusicSearch.WebSearchUri(CloudQuery.Text));
        }

        private static void LabelControl(Control control, string label)
        {
            control.ToolTip = label;
            AutomationProperties.SetName(control, label);
        }

        private void Refresh(string? notice = null)
        {
            bool empty = _queue.Count == 0;
            Heading.Text = notice ?? (_queue.Failed ? Local("无法播放，请重试或切歌", "Can't play. Retry or skip.")
                : empty ? Local("搜索歌曲或添加本地音乐", "Search or add local music")
                : Local("本地音乐", "Local music") + $"   ·   {_queue.Index + 1} / {_queue.Count}");
            QueueTitle.Text = Local("播放队列", "Queue") + $"   ·   {_queue.Count}";
            QueueHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            EmptyLibrary.Visibility = _queue.LibraryCount == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (MusicLibraryList.Items.Count != _queue.LibraryCount)
            {
                MusicLibraryList.ItemsSource = _queue.LibraryTitles;
                MusicLibraryList.SelectedIndex = _queue.LibraryCount - 1;
            }
            EnqueueButton.IsEnabled = PlayLibraryButton.IsEnabled = MusicLibraryList.SelectedIndex >= 0;
            if (MusicQueueList.Items.Count != _queue.Count) MusicQueueList.ItemsSource = _queue.Titles;
            MusicQueueList.SelectedIndex = empty ? -1 : _queue.Index;
            if (!empty) MusicQueueList.ScrollIntoView(MusicQueueList.SelectedItem);
            MusicRemove.IsEnabled = !empty;
            MiniTrackTitle.Text = empty ? Local("尚未选择歌曲", "No track selected")
                : Path.GetFileNameWithoutExtension(_queue.Current!);
            MiniTrackTitle.ToolTip = empty ? null : MiniTrackTitle.Text;
            ClearButton.IsEnabled = ToggleButton.IsEnabled = !empty;
            PreviousButton.IsEnabled = NextButton.IsEnabled = _queue.Count > 1;
            PlayIcon.Visibility = _queue.Playing ? Visibility.Collapsed : Visibility.Visible;
            PauseIcon.Visibility = _queue.Playing ? Visibility.Visible : Visibility.Collapsed;
            LabelControl(ToggleButton, _queue.Playing ? Local("暂停", "Pause") : Local("播放", "Play"));
            UpdateProgress();
        }

        internal static string FormatTime(TimeSpan time) => time.TotalHours >= 1
            ? FormattableString.Invariant($"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
            : FormattableString.Invariant($"{time.Minutes}:{time.Seconds:00}");

        internal static TimeSpan ClampPosition(double seconds, TimeSpan duration) =>
            TimeSpan.FromSeconds(Math.Clamp(seconds, 0, duration.TotalSeconds));

        private void UpdateProgress(bool readPosition = true)
        {
            bool visible = !_disposed && _opened && PlayerPanel.IsVisible && !_dragging;
            _progress.IsEnabled = visible && _queue.Playing;
            if (visible && readPosition) ReadPosition();
        }

        private void ProgressTick(object? sender, EventArgs e) => ReadPosition();

        private void ReadPosition()
        {
            if (_player is null || !_opened || _dragging) return;
            try { SetProgress(_player.Position); }
            catch (Exception) { PlaybackFailed(); }
        }

        private void SetProgress(TimeSpan position)
        {
            _syncingSeek = true;
            try
            {
                MusicSeek.IsEnabled = _duration > TimeSpan.Zero;
                MusicSeek.Maximum = MusicSeek.IsEnabled ? _duration.TotalSeconds : 1;
                MusicSeek.Value = MusicSeek.IsEnabled ? position.TotalSeconds : 0;
                ElapsedTime.Text = FormatTime(position);
                TotalTime.Text = MusicSeek.IsEnabled ? FormatTime(_duration) : "--:--";
            }
            finally { _syncingSeek = false; }
        }

        private void SeekStarted(object sender, DragStartedEventArgs e)
        {
            if (!MusicSeek.IsEnabled) return;
            _dragging = true;
            _progress.Stop();
        }

        private void SeekCompleted(object sender, DragCompletedEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            if (!e.Canceled) SeekTo(MusicSeek.Value);
            // 解码器可能异步定位，成功提交后不能立即用旧位置覆盖滑块。
            UpdateProgress(readPosition: e.Canceled);
        }

        private void SeekChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingSeek || !_opened || !MusicSeek.IsEnabled) return;
            ElapsedTime.Text = FormatTime(TimeSpan.FromSeconds(e.NewValue));
            // 拖动时只预览，松开才定位；点击轨道和键盘调节即时生效。
            if (!_dragging) SeekTo(e.NewValue);
        }

        private void SeekTo(double seconds)
        {
            if (_player is null || !_opened || _duration <= TimeSpan.Zero) return;
            try { _player.Position = ClampPosition(seconds, _duration); }
            catch (Exception) { PlaybackFailed(); }
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed) return;
            var dialog = new OpenFileDialog
            {
                Title = Local("选择本地音乐", "Choose local music"),
                Filter = Local("音乐文件", "Audio files") + "|*.mp3;*.wav;*.flac;*.m4a",
                Multiselect = true,
                AddToRecent = false,
                DereferenceLinks = false,
                RestoreDirectory = true,
                CheckFileExists = true
            };
            try
            {
                if (dialog.ShowDialog(Window.GetWindow(this)) != true || _disposed) return;
                bool skipped = false;
                foreach (string file in dialog.FileNames)
                    if (!_queue.Add(file)) skipped = true;
                Refresh(skipped ? Local("已跳过不可用的文件", "Skipped unavailable files") : null);
            }
            catch (Exception)
            {
                if (!_disposed) Refresh(Local("无法选择文件", "Cannot select files"));
            }
        }

        private void Library_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            EnqueueButton.IsEnabled = PlayLibraryButton.IsEnabled = MusicLibraryList.SelectedIndex >= 0;

        private void Library_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!e.IsRepeat) PlayLibrary_Click(sender, e);
        }

        private void Library_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject target &&
                ItemsControl.ContainerFromElement(MusicLibraryList, target) is ListBoxItem { IsSelected: true })
                PlayLibrary_Click(sender, e);
        }

        private void PlayLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed || MusicLibraryList.SelectedIndex < 0) return;
            var previous = _queue.Current;
            if (!_queue.PlayFromLibrary(MusicLibraryList.SelectedIndex))
            {
                Refresh(Local("文件不可用，请检查文件位置。", "File unavailable. Check its location."));
                return;
            }
            if (!String.Equals(previous, _queue.Current, StringComparison.OrdinalIgnoreCase)) ClosePlayer();
            ApplyPlayback();
        }

        private void Enqueue_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed || MusicLibraryList.SelectedIndex < 0) return;
            Refresh(_queue.EnqueueFromLibrary(MusicLibraryList.SelectedIndex)
                ? Local("已加入播放队列", "Added to queue") : Local("文件已不可用", "File unavailable"));
        }

        private void Queue_Click(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject target ||
                ItemsControl.ContainerFromElement(MusicQueueList, target) is not ListBoxItem { IsSelected: true } row) return;
            // 行内移除按钮不能触发点歌。
            for (var node = target; node is Visual && node != row; node = VisualTreeHelper.GetParent(node))
                if (node is Button) return;
            PlaySelected();
        }

        private void Queue_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is Button || e.Key is not (Key.Enter or Key.Delete)) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.Delete) Remove_Click(sender, e);
            else PlaySelected();
        }

        private void PlaySelected()
        {
            int index = MusicQueueList.SelectedIndex;
            if (_disposed || index < 0) return;
            if (index != _queue.Index) ClosePlayer();
            _queue.PlayAt(index);
            ApplyPlayback();
        }

        private void Remove_Click(object sender, RoutedEventArgs e) => RemoveTrack(MusicQueueList.SelectedIndex);

        private void RemoveRow_Click(object sender, RoutedEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(MusicQueueList, (Button)sender) is ListBoxItem row)
                RemoveTrack(MusicQueueList.ItemContainerGenerator.IndexFromContainer(row));
        }

        private void RemoveTrack(int index)
        {
            if (_disposed || index < 0) return;
            bool current = index == _queue.Index;
            if (current) ClosePlayer();
            _queue.RemoveAt(index);
            if (current) ApplyPlayback();
            else Refresh();
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            _queue.Toggle();
            ApplyPlayback();
        }

        private void Previous_Click(object sender, RoutedEventArgs e) => Switch(-1);
        private void Next_Click(object sender, RoutedEventArgs e) => Switch(1);

        private void Switch(int direction)
        {
            ClosePlayer();
            _queue.Move(direction);
            ApplyPlayback();
        }

        private void ApplyPlayback()
        {
            if (_disposed) return;
            try
            {
                if (_queue.Failed) ClosePlayer();
                else if (!_queue.Playing) _player?.Pause();
                else if (_player is not null) _player.Play();
                else
                {
                    // 每次切歌使用独立的事件源，旧文件迟到的事件不会影响新曲目。
                    var player = new MediaPlayer();
                    _player = player;
                    player.MediaOpened += PlayerOpened;
                    player.MediaEnded += PlayerEnded;
                    player.MediaFailed += PlayerFailed;
                    player.Volume = MusicVolume.Value / 100;
                    player.Open(new Uri(_queue.Current!, UriKind.Absolute));
                    if (_player == player) player.Play();
                }
            }
            catch (Exception) { PlaybackFailed(); }
            Refresh();
        }

        private void MuteMusic_Click(object sender, RoutedEventArgs e) =>
            MusicVolume.Value = MusicVolume.Value > 0 ? 0 : _lastAudible;

        private void UpdateMuteButton()
        {
            if (MuteMusic is null || MusicVolume is null) return;
            bool muted = MusicVolume.Value == 0;
            MusicWaves.Visibility = muted ? Visibility.Collapsed : Visibility.Visible;
            MusicCross.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;
            LabelControl(MuteMusic, muted ? Local("恢复音乐音量", "Unmute music") : Local("音乐静音", "Mute music"));
        }

        private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (e.NewValue > 0) _lastAudible = e.NewValue;
            UpdateMuteButton();
            if (_player is null) return;
            try { _player.Volume = e.NewValue / 100; }
            catch (Exception) { PlaybackFailed(); }
        }

        private void PlayerOpened(object? sender, EventArgs e)
        {
            if (_disposed || sender is not MediaPlayer player || player != _player) return;
            try
            {
                var duration = player.NaturalDuration;
                _duration = duration.HasTimeSpan ? duration.TimeSpan : TimeSpan.Zero;
                _opened = true;
                UpdateProgress();
            }
            catch (Exception) { PlaybackFailed(); }
        }

        private void PlayerEnded(object? sender, EventArgs e)
        {
            if (sender != _player || _disposed) return;
            ClosePlayer();
            _queue.Ended();
            ApplyPlayback();
        }

        private void PlayerFailed(object? sender, ExceptionEventArgs e)
        {
            if (sender == _player && !_disposed) PlaybackFailed();
        }

        private void PlaybackFailed()
        {
            ClosePlayer();
            _queue.Fail();
            Refresh();
        }

        private void ClosePlayer()
        {
            if (_player is not { } player) return;
            _player = null;
            _progress.Stop();
            _dragging = _opened = false;
            _duration = TimeSpan.Zero;
            SetProgress(TimeSpan.Zero);
            player.MediaOpened -= PlayerOpened;
            player.MediaEnded -= PlayerEnded;
            player.MediaFailed -= PlayerFailed;
            try { player.Close(); }
            catch (Exception) { /* 系统解码器可能已在失败时释放资源。 */ }
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            ClosePlayer();
            _queue.Clear();
            Refresh();
            LocalSource.Focus();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _progress.Stop();
            _progress.Tick -= ProgressTick;
            ExpandedChanged = null;
            OpenInBrowser = null;
            ResetSearch();
            ClosePlayer();
            _queue.Clear(forgetLibrary: true);
            Refresh();
            IsEnabled = false;
        }
    }

    internal enum MusicPlaybackMode { Sequential, RepeatOne, Shuffle }

    internal sealed class OverlayMusicQueue
    {
        private readonly List<string> _files = new();
        private readonly List<string> _library = new();
        public int LibraryCount => _library.Count;
        public string[] LibraryTitles => _library.Select(p => Path.GetFileNameWithoutExtension(p)).ToArray();
        public MusicPlaybackMode Mode { get; private set; }

        // Queue indices distinguish repeated occurrences of the same local file.
        private readonly List<int> _shuffleHistory = new();
        private void RememberCurrent()
        {
            if (_shuffleHistory.Count >= 256) _shuffleHistory.RemoveAt(0);
            _shuffleHistory.Add(Index);
        }

        public void CycleMode()
        {
            _shuffleHistory.Clear();
            Mode = Mode switch
            {
                MusicPlaybackMode.Sequential => MusicPlaybackMode.RepeatOne,
                MusicPlaybackMode.RepeatOne => MusicPlaybackMode.Shuffle,
                _ => MusicPlaybackMode.Sequential
            };
        }

        public int Count => _files.Count;
        public string[] Titles => _files.Select(p => Path.GetFileNameWithoutExtension(p)).ToArray();
        public void Select(int index)
        {
            if (index < 0 || index >= Count) return;
            Index = index;
            CheckCurrent();
        }
        public int Index { get; private set; }
        public string? Current => Count == 0 ? null : _files[Index];
        public bool Playing { get; private set; }
        public bool Failed { get; private set; }

        public bool Add(string path)
        {
            if (!IsLocalAudio(path)) return false;
            if (!_library.Contains(path, StringComparer.OrdinalIgnoreCase)) _library.Add(path);
            _files.Add(path);
            return true;
        }

        public bool EnqueueFromLibrary(int index) => index >= 0 && index < LibraryCount && Add(_library[index]);

        public bool PlayFromLibrary(int libraryIndex)
        {
            if (libraryIndex < 0 || libraryIndex >= LibraryCount) return false;
            string file = _library[libraryIndex];
            if (!IsLocalAudio(file)) return false;
            int index = string.Equals(Current, file, StringComparison.OrdinalIgnoreCase)
                ? Index : _files.FindIndex(p => string.Equals(p, file, StringComparison.OrdinalIgnoreCase));
            if (index < 0) { index = Count; _files.Add(file); }
            PlayAt(index);
            return true;
        }

        public void PlayAt(int index)
        {
            if (index < 0 || index >= Count) return;
            if (Mode == MusicPlaybackMode.Shuffle && Index != index) RememberCurrent();
            Playing = true;
            Select(index);
        }

        public void RemoveAt(int index)
        {
            if (index < 0 || index >= Count) return;
            _files.RemoveAt(index);
            for (int i = _shuffleHistory.Count - 1; i >= 0; --i)
            {
                if (_shuffleHistory[i] == index) _shuffleHistory.RemoveAt(i);
                else if (_shuffleHistory[i] > index) _shuffleHistory[i]--;
            }
            if (Count == 0) Clear();
            else if (index < Index) Index--;
            else if (index == Index) Select(Index % Count);
        }

        public void Toggle()
        {
            if (Count == 0) return;
            Playing = !Playing;
            CheckCurrent();
        }

        public void Move(int direction)
        {
            if (Count == 0) return;
            if (Mode == MusicPlaybackMode.Shuffle && direction < 0 && _shuffleHistory.Count > 0)
            {
                Index = _shuffleHistory[^1];
                _shuffleHistory.RemoveAt(_shuffleHistory.Count - 1);
                CheckCurrent();
                return;
            }
            if (Mode == MusicPlaybackMode.Shuffle && direction > 0 && Count > 1)
            {
                RememberCurrent();
                direction = Random.Shared.Next(1, Count);
            }
            Index = (Index + direction + Count) % Count;
            CheckCurrent();
        }

        public void Ended()
        {
            if (!Playing) return;
            if (Mode == MusicPlaybackMode.RepeatOne) CheckCurrent();
            else
            {
                if (Mode == MusicPlaybackMode.Sequential) Playing = Index + 1 < Count;
                Move(1);
            }
        }

        private void CheckCurrent()
        {
            Failed = false;
            if (Playing && !IsLocalAudio(Current!)) Fail();
        }

        public void Fail()
        {
            Playing = false;
            Failed = Count > 0;
        }

        public void Clear(bool forgetLibrary = false)
        {
            if (forgetLibrary) _library.Clear();
            _shuffleHistory.Clear();
            _files.Clear();
            Index = 0;
            Playing = Failed = false;
        }

        private static bool IsLocalAudio(string path)
        {
            // 在任何文件访问之前排除 URL、UNC、设备路径、备用数据流和映射网络盘。
            if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0)
                return false;
            try
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension is not (".mp3" or ".wav" or ".flac" or ".m4a") ||
                    new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable) ||
                    !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase))
                    return false;

                // 逐层检查，避免跟随目录联接、符号链接或云端占位文件。
                const FileAttributes excluded = FileAttributes.ReparsePoint | FileAttributes.Offline;
                for (int i = path.IndexOf('\\', 3); i >= 0; i = path.IndexOf('\\', i + 1))
                    if ((File.GetAttributes(path[..i]) & excluded) != 0) return false;
                if ((File.GetAttributes(path) & (excluded | FileAttributes.Directory)) != 0) return false;

                // 拒绝只改了后缀的播放列表；真正的解码交给系统。
                using var stream = File.OpenRead(path);
                Span<byte> header = stackalloc byte[12];
                stream.ReadExactly(header);
                return extension switch
                {
                    ".wav" => header.StartsWith("RIFF"u8) && header[8..].SequenceEqual("WAVE"u8),
                    ".mp3" => header.StartsWith("ID3"u8) || (header[0] == 0xff && (header[1] & 0xe0) == 0xe0),
                    ".flac" => header.StartsWith("fLaC"u8),
                    ".m4a" => header[4..8].SequenceEqual("ftyp"u8),
                    _ => false
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return false;
            }
        }
    }
}
