using System.Net.Http;
using System.Text.Json;

namespace Bloxstrap.Utility
{
    /// <summary>
    /// Roblox official local FastFlag allowlist.
    /// Reads DFStringAllowedPublicFlags from clientsettingscdn.roblox.com and caches the last good result.
    /// Never throws away cached data on network or parse failures.
    /// </summary>
    public static class RobloxFastFlagAllowlist
    {
        public const string SettingsUrl = "https://clientsettingscdn.roblox.com/v2/settings/application/PCDesktopClient";
        public const string SettingName = "DFStringAllowedPublicFlags";
        public const string AnnouncementUrl = "https://devforum.roblox.com/t/allowlist-for-local-client-configuration-via-fast-flags/3966569";

        private static readonly object Sync = new();
        private static HashSet<string>? _current;
        private static bool _live;

        public static HashSet<string>? Current
        {
            get { lock (Sync) return _current is null ? null : new HashSet<string>(_current, StringComparer.Ordinal); }
        }

        public static HashSet<string>? ParsePayload(string? payload)
        {
            if (string.IsNullOrWhiteSpace(payload))
                return null;

            try
            {
                using var doc = JsonDocument.Parse(payload);
                if (!doc.RootElement.TryGetProperty("applicationSettings", out var settings) ||
                    !settings.TryGetProperty(SettingName, out var encoded) ||
                    encoded.ValueKind != JsonValueKind.String)
                    return null;

                string? b64 = encoded.GetString();
                if (string.IsNullOrWhiteSpace(b64))
                    return null;

                byte[] raw = Convert.FromBase64String(b64);
                using var listDoc = JsonDocument.Parse(raw);

                if (!listDoc.RootElement.TryGetProperty("Allowed", out var allowed) || allowed.ValueKind != JsonValueKind.Array)
                    return null;

                var result = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in allowed.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        string? name = item.GetString();
                        if (!string.IsNullOrWhiteSpace(name))
                            result.Add(name.Trim());
                    }
                }

                return result.Count > 0 ? result : null;
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                return null;
            }
        }

        /// <summary>
        /// A null or empty allowlist means we could not fetch or cache the official list yet.
        /// In that case we do not flag anything as disallowed, to avoid false warnings.
        /// </summary>
        public static bool IsAllowed(string flagName, IReadOnlySet<string>? allowlist)
        {
            if (allowlist is null || allowlist.Count == 0)
                return true;

            return allowlist.Contains(flagName);
        }

        public static HashSet<string>? LoadCache(string cachePath)
        {
            try
            {
                if (!File.Exists(cachePath))
                    return null;

                using var doc = JsonDocument.Parse(File.ReadAllText(cachePath));
                if (!doc.RootElement.TryGetProperty("flags", out var arr) || arr.ValueKind != JsonValueKind.Array)
                    return null;

                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in arr.EnumerateArray())
                {
                    string? s = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(s))
                        set.Add(s.Trim());
                }

                return set.Count > 0 ? set : null;
            }
            catch
            {
                return null;
            }
        }

        public static void SaveCache(string cachePath, IEnumerable<string> flags)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                string json = JsonSerializer.Serialize(new { flags = flags.OrderBy(x => x, StringComparer.Ordinal).ToArray() });
                string tmp = cachePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, cachePath, true);
            }
            catch
            {
                // cache is best-effort only
            }
        }

        /// <summary>
        /// Refreshes the allowlist from Roblox. Returns (true, count) when fetched live,
        /// (false, cachedCount) when falling back to cache, or (false, 0) when unavailable.
        /// </summary>
        public static async Task<(bool Online, int Count)> RefreshAsync(HttpClient http, string cachePath, bool force = false, CancellationToken ct = default)
        {
            HashSet<string>? existing;
            lock (Sync)
            {
                existing = _current;
                if (existing is not null && _live && !force) return (true, existing.Count);
            }

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, SettingsUrl);
                using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

                var parsed = ParsePayload(body);
                if (parsed is not null)
                {
                    lock (Sync) { _current = new HashSet<string>(parsed, StringComparer.Ordinal); _live = true; }
                    SaveCache(cachePath, parsed);
                    return (true, parsed.Count);
                }
            }
            catch
            {
                // fall through to cache
            }

            HashSet<string>? fallback = existing ?? LoadCache(cachePath);
            lock (Sync)
            {
                if (_live && _current is not null && !force) return (true, _current.Count);
                _current = fallback is null ? null : new HashSet<string>(fallback, StringComparer.Ordinal);
                _live = false;
            }

            return (false, fallback?.Count ?? 0);
        }
    }
}
