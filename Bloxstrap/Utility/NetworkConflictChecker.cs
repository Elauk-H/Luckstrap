namespace Bloxstrap.Utility
{
    /// <summary>
    /// Pure checks for local misconfigurations that cause Roblox join failures (such as error 529).
    /// Kept free of WPF/App singletons for easy unit testing.
    /// </summary>
    public static class NetworkConflictChecker
    {
        private static readonly string[] ProtectedDomains =
        {
            "roblox.com", "rbxcdn.com", "rbxinfra.com"
        };

        public static List<string> FindRobloxHostsEntries(string? hostsContent)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(hostsContent))
                return result;

            foreach (string rawLine in hostsContent.Split('\n'))
            {
                string line = rawLine;
                int hashIdx = line.IndexOf('#');
                if (hashIdx >= 0)
                    line = line.Substring(0, hashIdx);

                line = line.Trim();
                if (line.Length == 0)
                    continue;

                string[] tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length < 2)
                    continue;

                foreach (string domainToken in tokens.Skip(1))
                {
                    string domain = domainToken.TrimEnd('.').ToLowerInvariant();
                    bool isRoblox = ProtectedDomains.Any(d => domain == d || domain.EndsWith("." + d, StringComparison.Ordinal));
                    if (isRoblox)
                    {
                        result.Add($"{tokens[0]} {domain}");
                        break;
                    }
                }
            }

            return result;
        }

        public static List<string> FindExistingPaths(IEnumerable<string> candidatePaths)
        {
            var found = new List<string>();
            foreach (string p in candidatePaths)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                        found.Add(p);
                }
                catch { }
            }
            return found;
        }
    }
}
