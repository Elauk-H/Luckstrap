using System.Text.Json;

namespace Bloxstrap.Utility
{
    public sealed class LegacyImportResult
    {
        public int FlagsAdded { get; set; }
        public int FlagsUpdated { get; set; }
        public int ModFilesCopied { get; set; }
        public int ModFilesSkipped { get; set; }
        public List<string> Sources { get; } = new();
    }

    /// <summary>
    /// Imports settings from Corestrap / Bloxstrap installations.
    /// Scope is deliberately narrow and safe: FFlags (ClientAppSettings.json) and custom Mods files only.
    /// Never touches account cookies, never overwrites Settings.json, never overwrites existing custom mod files.
    /// Pure IO + dictionary logic so it is unit-testable without WPF.
    /// </summary>
    public static class LegacyConfigImporter
    {
        private static readonly string[] CandidateFolderNames = { "Corestrap", "Bloxstrap" };

        public static List<string> DetectSources(string localAppDataRoot, string? excludeBaseDir = null)
        {
            var found = new List<string>();

            foreach (string name in CandidateFolderNames)
            {
                string dir = Path.Combine(localAppDataRoot, name);
                if (!Directory.Exists(dir))
                    continue;

                if (excludeBaseDir is not null && PathsEqual(dir, excludeBaseDir))
                    continue;

                if (ResolveFlagsFile(dir) is not null || HasAnyModFile(dir))
                    found.Add(dir);
            }

            return found;
        }

        public static string? ResolveFlagsFile(string sourceDir)
        {
            string p1 = Path.Combine(sourceDir, "Modifications", "ClientSettings", "ClientAppSettings.json");
            if (File.Exists(p1)) return p1;

            string p2 = Path.Combine(sourceDir, "ClientSettings", "ClientAppSettings.json");
            if (File.Exists(p2)) return p2;

            return null;
        }

        public static Dictionary<string, string> ParseFlagsJson(string? json)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(json))
                return result;

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return result;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                string? value = prop.Value.ValueKind switch
                {
                    JsonValueKind.String => prop.Value.GetString(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.Number => prop.Value.GetRawText(),
                    _ => null
                };

                if (value is not null)
                    result[prop.Name] = value;
            }

            return result;
        }

        public static void MergeFlags(IDictionary<string, string> target, IEnumerable<KeyValuePair<string, string>> incoming, ref int added, ref int updated)
        {
            foreach (var kv in incoming)
            {
                if (!target.TryGetValue(kv.Key, out string? oldVal))
                {
                    target[kv.Key] = kv.Value;
                    added++;
                }
                else if (!string.Equals(oldVal, kv.Value, StringComparison.Ordinal))
                {
                    target[kv.Key] = kv.Value;
                    updated++;
                }
            }
        }

        public static LegacyImportResult RunImport(IEnumerable<string> sourceDirs, string targetBaseDir, IDictionary<string, string> liveFlags)
        {
            var result = new LegacyImportResult();
            string targetMods = Path.Combine(targetBaseDir, "Modifications");

            foreach (string src in sourceDirs)
            {
                try
                {
                    string? flagsFile = ResolveFlagsFile(src);
                    if (flagsFile is not null)
                    {
                        try
                        {
                            var parsed = ParseFlagsJson(File.ReadAllText(flagsFile));
                            int added = 0, updated = 0;
                            MergeFlags(liveFlags, parsed, ref added, ref updated);
                            result.FlagsAdded += added;
                            result.FlagsUpdated += updated;
                        }
                        catch
                        {
                            // unreadable JSON in one source should not block the rest
                        }
                    }

                    string srcMods = Path.Combine(src, "Modifications");
                    if (Directory.Exists(srcMods))
                    {
                        foreach (string file in Directory.EnumerateFiles(srcMods, "*", SearchOption.AllDirectories))
                        {
                            string rel = Path.GetRelativePath(srcMods, file);
                            string firstSeg = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];

                            if (firstSeg.Equals("ClientSettings", StringComparison.OrdinalIgnoreCase))
                                continue;

                            string dest = Path.Combine(targetMods, rel);
                            if (File.Exists(dest))
                            {
                                result.ModFilesSkipped++;
                                continue;
                            }

                            try
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                                File.Copy(file, dest);
                                result.ModFilesCopied++;
                            }
                            catch
                            {
                                result.ModFilesSkipped++;
                            }
                        }
                    }

                    result.Sources.Add(Path.GetFileName(src.TrimEnd(Path.DirectorySeparatorChar)));
                }
                catch
                {
                    // skip unreadable source directory
                }
            }

            return result;
        }

        private static bool HasAnyModFile(string sourceDir)
        {
            string mods = Path.Combine(sourceDir, "Modifications");
            if (!Directory.Exists(mods))
                return false;

            try
            {
                foreach (string file in Directory.EnumerateFiles(mods, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(mods, file);
                    string firstSeg = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
                    if (!firstSeg.Equals("ClientSettings", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }

            return false;
        }

        private static bool PathsEqual(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar),
                          Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar),
                          StringComparison.OrdinalIgnoreCase);
    }
}
