namespace Bloxstrap.Utility
{
    internal sealed record OverlayEntry(bool Enabled, bool Locked, double X, double Y);

    internal sealed class OverlayLayoutStore
    {
        private static readonly JsonSerializerOptions EntryOptions = new() { RespectRequiredConstructorParameters = true };
        private readonly string _path;
        private readonly HashSet<string> _changed = new(StringComparer.Ordinal);
        private Dictionary<string, OverlayEntry> _entries;

        internal OverlayLayoutStore(string path)
        {
            _path = path;
            try
            {
                _entries = Read(path, out _);
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                _entries = new(StringComparer.Ordinal);
            }
        }

        internal OverlayEntry? Get(string id) => IsKnown(id) ? _entries.GetValueOrDefault(id) : null;

        internal void Set(string id, OverlayEntry entry)
        {
            if (!IsKnown(id) || Normalize(entry) is not { } valid)
                return;

            _entries[id] = valid;
            _changed.Add(id);
        }

        private static bool IsKnown(string id) => id is "Hub" or "Music" or "Browser" or "Ball" or "Clock" or "Timer" or "Volume";

        private static OverlayEntry? Normalize(OverlayEntry? entry)
        {
            if (entry is null || !double.IsFinite(entry.X) || !double.IsFinite(entry.Y))
                return null;

            return !entry.Enabled && entry.Locked ? entry with { Locked = false } : entry;
        }

        private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException;

        private static Dictionary<string, OverlayEntry> Read(string path, out bool damaged)
        {
            var entries = new Dictionary<string, OverlayEntry>(StringComparer.Ordinal);
            damaged = false;
            try
            {
                using var stream = File.OpenRead(path);
                // 布局仅需几百字节，不把异常大文件读入内存。
                if (stream.Length > 64 * 1024)
                {
                    damaged = true;
                    return entries;
                }

                using var reader = new StreamReader(stream);
                using var doc = JsonDocument.Parse(reader.ReadToEnd(), new JsonDocumentOptions { AllowDuplicateProperties = false });
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    damaged = true;
                    return entries;
                }

                foreach (var property in doc.RootElement.EnumerateObject())
                {
                    if (!IsKnown(property.Name))
                        continue;

                    try
                    {
                        if (Normalize(property.Value.Deserialize<OverlayEntry>(EntryOptions)) is { } entry)
                            entries[property.Name] = entry;
                        else
                            damaged = true;
                    }
                    catch (JsonException)
                    {
                        damaged = true;
                    }
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // 首次启动没有布局文件。
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                damaged = true;
            }
            return entries;
        }

        internal bool Save()
        {
            if (_changed.Count == 0)
                return true;

            try
            {
                string path = Path.GetFullPath(_path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // 多个游戏实例可能同时运行，只合并本实例改动的窗口。
                using var gate = new FileStream(path + ".lock", FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose);
                var entries = Read(path, out bool damaged);
                foreach (string id in _changed)
                    entries[id] = _entries[id];

                string temp = path + $".{Guid.NewGuid():N}.tmp";
                try
                {
                    File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(entries));
                    if (damaged)
                    {
                        string backup = path + ".corrupt";
                        if (File.Exists(backup))
                            backup += $".{Guid.NewGuid():N}";
                        File.Replace(temp, path, backup);
                    }
                    else
                    {
                        File.Move(temp, path, overwrite: true);
                    }
                }
                finally
                {
                    File.Delete(temp);
                }

                _entries = entries;
                _changed.Clear();
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                return false;
            }
        }
    }
}
