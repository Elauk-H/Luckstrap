namespace Bloxstrap.Integrations
{
    internal sealed record CloudSong(long Id, string Title, string Artists, string Album, string Duration)
    {
        public Uri Page => new($"https://music.163.com/#/song?id={Id.ToString(CultureInfo.InvariantCulture)}");
    }

    internal static class CloudMusicSearch
    {
        private const int Limit = 12;

        // 与启动器和网页会话隔离，拒绝重定向，仅读取公开搜索结果。
        private static readonly HttpClient Client = new(new HttpClientHandler
        {
            UseCookies = false,
            UseDefaultCredentials = false,
            AllowAutoRedirect = false
        })
        {
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = 512 * 1024
        };

        private static string Escape(string keyword)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(keyword);
            return Uri.EscapeDataString(keyword.Trim());
        }

        internal static Uri RequestUri(string keyword) =>
            new($"https://music.163.com/api/search/get/web?s={Escape(keyword)}&type=1&limit={Limit}&offset=0");

        internal static Uri WebSearchUri(string keyword) =>
            new($"https://music.163.com/#/search/m/?s={Escape(keyword)}&type=1");

        internal static async Task<IReadOnlyList<CloudSong>> SearchAsync(string keyword, CancellationToken token)
        {
            string json = await Client.GetStringAsync(RequestUri(keyword), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return Parse(json);
        }

        private static JsonElement Field(JsonElement item, string key) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) ? value : default;

        private static long? Number(JsonElement item, string key)
        {
            var value = Field(item, key);
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) ? n : null;
        }

        private static string Name(JsonElement item)
        {
            var value = Field(item, "name");
            return value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";
        }

        internal static IReadOnlyList<CloudSong> Parse(string json)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var result = Field(root, "result");
            if (Number(root, "code") != 200 || result.ValueKind != JsonValueKind.Object)
                throw new JsonException("网易云音乐搜索未返回有效结果。");

            var songs = Field(result, "songs");
            if ((songs.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) && Number(result, "songCount") == 0)
                return [];
            if (songs.ValueKind != JsonValueKind.Array)
                throw new JsonException("网易云音乐搜索未返回歌曲列表。");

            var seen = new HashSet<long>();
            var matches = new List<CloudSong>();
            foreach (var song in songs.EnumerateArray())
            {
                long id = Number(song, "id") ?? 0;
                string title = Name(song);
                if (id <= 0 || title.Length == 0 || !seen.Add(id)) continue;

                var artists = Field(song, "artists");
                string names = artists.ValueKind == JsonValueKind.Array
                    ? string.Join(" / ", artists.EnumerateArray().Select(Name).Where(name => name.Length > 0)) : "";
                long ms = Number(song, "duration") ?? 0;
                string duration = ms > 0 ? $"{ms / 60000}:{ms / 1000 % 60:00}" : "—";
                matches.Add(new CloudSong(id, title, names.Length == 0 ? "—" : names, Name(Field(song, "album")), duration));
                if (matches.Count == Limit) break;
            }
            if (matches.Count == 0 && songs.GetArrayLength() > 0)
                throw new JsonException("网易云音乐搜索结果中没有有效的歌曲记录。");
            return matches;
        }
    }
}
