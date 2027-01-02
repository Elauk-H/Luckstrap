using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloxstrap.Integrations;
using Microsoft.Win32;

namespace Bloxstrap.UI.Elements.Dialogs
{
    public partial class OverlayMusicControl : UserControl, IDisposable
    {
        internal event Action<Uri>? OpenInBrowser;

        private CancellationTokenSource? _search;
        private readonly OverlayMusicQueue _queue = new();
        private MediaPlayer? _player;
        private bool _disposed, _syncingQueue;

        private static string Local(string zh, string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

        public OverlayMusicControl()
        {
            InitializeComponent();
            CloudSource.Content = Local("网易云音乐", "NetEase Music");
            LocalSource.Content = Local("本地音乐", "Local music");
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
            QueueHint.Text = Local("添加本地歌曲，开始播放", "Add local tracks to get started");
            LabelControl(MusicQueueList, Local("播放列表", "Playlist"));
            LabelControl(AddButton, Local("添加本地音乐文件", "Add local music files"));
            LabelControl(ClearButton, Local("清空播放列表", "Clear queue"));
            LabelControl(PreviousButton, Local("上一首", "Previous track"));
            LabelControl(NextButton, Local("下一首", "Next track"));
            LabelControl(MusicVolume, Local("音乐音量", "Music volume"));
            Refresh();
        }

        private void Source_Click(object sender, RoutedEventArgs e)
        {
            bool cloud = sender == CloudSource;
            CloudSource.Tag = cloud ? "Active" : null;
            LocalSource.Tag = cloud ? null : "Active";
            CloudPanel.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
            LocalPanel.Visibility = cloud ? Visibility.Collapsed : Visibility.Visible;
            if (cloud) CloudQuery.Focus();
        }

        private void ShowNotice(string text, bool offerWebSearch = false)
        {
            CloudResults.ItemsSource = null;
            SearchNotice.Visibility = Visibility.Visible;
            SearchStatus.Text = text;
            WebSearch.Visibility = offerWebSearch ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ResetSearch()
        {
            var previous = _search;
            _search = null;
            previous?.Cancel();
            QueryHint.Visibility = CloudQuery.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            CloudSearch.IsEnabled = !string.IsNullOrWhiteSpace(CloudQuery.Text);
            ShowNotice(Local("按回车搜索，点击结果打开网易云歌曲页。",
                "Press Enter to search. Select a result to open its NetEase page."));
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
                : Local("本地音乐", "Local music") + (empty ? "" : $"   {_queue.Index + 1} / {_queue.Count}"));
            EmptyQueue.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            _syncingQueue = true;
            try
            {
                if (MusicQueueList.Items.Count != _queue.Count) MusicQueueList.ItemsSource = _queue.Titles;
                MusicQueueList.SelectedIndex = empty ? -1 : _queue.Index;
                if (!empty) MusicQueueList.ScrollIntoView(MusicQueueList.SelectedItem);
            }
            finally { _syncingQueue = false; }
            TrackTitle.Text = empty ? Local("播放列表为空", "Empty playlist")
                : Path.GetFileNameWithoutExtension(_queue.Current!);
            TrackTitle.ToolTip = empty ? null : TrackTitle.Text;
            ClearButton.IsEnabled = ToggleButton.IsEnabled = !empty;
            PreviousButton.IsEnabled = NextButton.IsEnabled = _queue.Count > 1;
            PlayIcon.Visibility = _queue.Playing ? Visibility.Collapsed : Visibility.Visible;
            PauseIcon.Visibility = _queue.Playing ? Visibility.Visible : Visibility.Collapsed;
            LabelControl(ToggleButton, _queue.Playing ? Local("暂停", "Pause") : Local("播放", "Play"));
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

        private void ChooseTrack(object sender, SelectionChangedEventArgs e)
        {
            if (_disposed || _syncingQueue || MusicQueueList.SelectedIndex < 0 || MusicQueueList.SelectedIndex == _queue.Index) return;
            ClosePlayer();
            _queue.Select(MusicQueueList.SelectedIndex);
            ApplyPlayback();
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

        private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_player is null) return;
            try { _player.Volume = e.NewValue / 100; }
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
            AddButton.Focus();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            OpenInBrowser = null;
            ResetSearch();
            ClosePlayer();
            _queue.Clear();
            Refresh();
            IsEnabled = false;
        }
    }

    internal sealed class OverlayMusicQueue
    {
        private readonly List<string> _files = new();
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
            _files.Add(path);
            return true;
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
            Index = (Index + direction + Count) % Count;
            CheckCurrent();
        }

        public void Ended()
        {
            if (!Playing) return;
            Playing = Index + 1 < Count;
            Move(1);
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

        public void Clear()
        {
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
