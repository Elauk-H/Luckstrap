using System.Windows.Threading;

namespace Bloxstrap.Utility
{
    // 仅用于游戏实况进程。不能调用 JsonManager.Load：读取失败时它可能会写回整份设置。
    internal sealed class OverlayThemeSync : IDisposable
    {
        private readonly Dispatcher _dispatcher = App.Current.Dispatcher;
        private readonly string _path = App.Settings.FileLocation;
        private readonly Action _apply;
        private readonly FileSystemWatcher? _watcher;
        private CancellationTokenSource? _pending;
        private bool _disposed;

        internal OverlayThemeSync(Action apply)
        {
            _apply = apply;
            try
            {
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(_path)!, Path.GetFileName(_path))
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                // JsonManager.Save 通过 File.Replace 或 File.Move 发布临时文件。
                _watcher.Changed += OnChanged;
                _watcher.Created += OnChanged;
                _watcher.Renamed += OnChanged;
                _watcher.Deleted += OnChanged;
                _watcher.Error += OnChanged;
                _watcher.EnableRaisingEvents = true;
                ScheduleRefresh(); // 补上进程加载设置到开始监听之间的变化。
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or System.ComponentModel.Win32Exception)
            {
                _watcher?.Dispose();
                App.Logger.WriteException(nameof(OverlayThemeSync), ex);
            }
        }

        private void OnChanged(object sender, EventArgs e) =>
            _dispatcher.InvokeAsync(ScheduleRefresh, DispatcherPriority.Background);

        private void ScheduleRefresh()
        {
            if (_disposed)
                return;

            _pending?.Cancel();
            _pending?.Dispose();
            _pending = new CancellationTokenSource();
            _ = RefreshAsync(_pending.Token);
        }

        private async Task RefreshAsync(CancellationToken token)
        {
            try
            {
                await Task.Delay(150, token).ConfigureAwait(false);
                var appearance = await ReadAsync(_path, token).ConfigureAwait(false);
                if (appearance is null)
                    return;

                await _dispatcher.InvokeAsync(() =>
                {
                    if (!_disposed && !token.IsCancellationRequested && appearance.ApplyTo(App.Settings.Prop))
                        _apply();
                }, DispatcherPriority.Background, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                App.Logger.WriteException(nameof(OverlayThemeSync), ex);
            }
        }

        internal static async Task<Appearance?> ReadAsync(string path, CancellationToken token)
        {
            for (int attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    return JsonSerializer.Deserialize<Appearance>(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    if (attempt == 4)
                        return null;
                    await Task.Delay(75 << attempt, token).ConfigureAwait(false);
                }
            }
        }

        internal sealed record Appearance(Theme? Theme, string? ThemeStyle, string? AccentColor,
            BackdropMode? BackdropMode, int? GlassTintPercent, int? GlassCardPercent, bool? AutoDayNight)
        {
            internal bool ApplyTo(Settings current)
            {
                bool automatic = AutoDayNight ?? current.AutoDayNight;
                var theme = Theme is { } t && Enum.IsDefined(t) ? t : current.Theme;
                var mode = BackdropMode is { } m && Enum.IsDefined(m) ? m : current.BackdropMode;
                string style = ThemeStyle ?? current.ThemeStyle;
                string accent = AccentColor ?? current.AccentColor;
                int tint = GlassTintPercent is { } a ? Math.Clamp(a, 0, 100) : current.GlassTintPercent;
                int card = GlassCardPercent is { } b ? Math.Clamp(b, 0, 100) : current.GlassCardPercent;
                if (current.AutoDayNight == automatic && current.Theme == theme && current.BackdropMode == mode &&
                    current.ThemeStyle == style && current.AccentColor == accent &&
                    current.GlassTintPercent == tint && current.GlassCardPercent == card)
                    return false;

                current.AutoDayNight = automatic;
                current.Theme = theme;
                current.ThemeStyle = style;
                current.AccentColor = accent;
                current.BackdropMode = mode;
                current.GlassTintPercent = tint;
                current.GlassCardPercent = card;
                return true;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _watcher?.Dispose();
            _pending?.Cancel();
            _pending?.Dispose();
        }
    }
}
