namespace Bloxstrap.Utility
{
    internal static class OverlayPreferences
    {
        private static string CapKey => FastFlagManager.PresetFlags["Rendering.Framerate"];
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        internal static int? ReadCap(IReadOnlyDictionary<string, object> current) =>
            current.TryGetValue(CapKey, out var value) &&
            int.TryParse(value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cap) && cap > 0
                ? cap : null;

        internal static Dictionary<string, object> Read(string path) => Parse(ReadSnapshot(path));

        private static byte[]? ReadSnapshot(string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        private static Dictionary<string, object> Parse(byte[]? bytes)
        {
            var flags = new Dictionary<string, object>(StringComparer.Ordinal);
            if (bytes is null)
                return flags;

            try
            {
                int offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
                using var doc = JsonDocument.Parse(bytes.AsMemory(offset));
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException(Strings.Dlg_057);

                foreach (var property in doc.RootElement.EnumerateObject())
                {
                    string key = property.Name;
                    if (key.Length == 0 || key != key.Trim())
                        throw new InvalidDataException(Strings.Dlg_057);

                    // 保留用户原有的数字和布尔类型；不能把嵌套的方案文件当成客户端配置覆盖。
                    object value = property.Value.ValueKind switch
                    {
                        JsonValueKind.String => property.Value.GetString()!,
                        JsonValueKind.Number => property.Value.Clone(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => throw new InvalidDataException(Strings.Dlg_057)
                    };
                    if (!flags.TryAdd(key, value))
                        throw new InvalidDataException($"{key}: {Strings.Menu_FastFlagEditor_AlreadyExists}");
                }
                return flags;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                throw new InvalidDataException(Strings.Dlg_057, ex);
            }
        }

        internal static Dictionary<string, object> Save(string path, FastFlagProfile? profile, int? fps)
        {
            if (fps is not (null or 0 or 60 or 120 or 144 or 240))
                throw new ArgumentOutOfRangeException(nameof(fps));
            if (profile is null && fps is null)
                return Read(path);

            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // 启动器不会分发 .lock 文件。独占锁覆盖多个悬浮窗实例的整个读改写过程。
            using var gate = new FileStream(path + ".overlay.lock", FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 1, FileOptions.DeleteOnClose);
            byte[]? original = ReadSnapshot(path);
            var current = Parse(original);
            var next = profile is null ? current : FastFlagProfileDefaults.BuildFlags(profile, current, replaceAll: false);
            if (fps == 0)
            {
                if (!next.Remove(CapKey) && profile is null)
                    return next;
            }
            else if (fps.HasValue)
                next[CapKey] = fps.Value.ToString(CultureInfo.InvariantCulture);

            string temp = path + $".{Guid.NewGuid():N}.tmp.lock";
            try
            {
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(next, JsonOptions));
                if (original is null)
                {
                    File.Move(temp, path);
                }
                else
                {
                    // 主窗口或外部编辑器不持有悬浮窗锁，替换前再按内容核对一次。
                    if (!original.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                        throw new IOException("ClientAppSettings.json 已更改，请重新读取后再保存。");
                    File.Replace(temp, path, path + ".overlay.bak.lock");
                }
                return next;
            }
            finally
            {
                File.Delete(temp);
            }
        }
    }
}
