using Bloxstrap.AppData;
using System.ComponentModel;

namespace Bloxstrap
{
    static class Utilities
    {
        private static readonly Regex GamesUrlRegex = new(@"games/(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex PlaceIdRegex = new(@"placeId=(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DigitsRegex = new(@"^\d+$", RegexOptions.Compiled);

        /// <summary>
        /// 从 Place ID、游戏链接、roblox:// 链接里抠出 placeId。
        /// 快速启动页和收藏夹都用这个，别各写一份
        /// </summary>
        public static string ExtractPlaceId(string? input)
        {
            if (String.IsNullOrWhiteSpace(input))
                return String.Empty;

            input = input.Trim();

            if (DigitsRegex.IsMatch(input))
                return input;

            Match match = GamesUrlRegex.Match(input);
            if (match.Success)
                return match.Groups[1].Value;

            match = PlaceIdRegex.Match(input);
            if (match.Success)
                return match.Groups[1].Value;

            return String.Empty;
        }

        public static void ShellExecute(string website)
        {
            try
            {
                Process.Start(new ProcessStartInfo 
                { 
                    FileName = website, 
                    UseShellExecute = true 
                });
            }
            catch (Win32Exception ex)
            {
                // lmfao

                if (ex.NativeErrorCode != (int)ErrorCode.CO_E_APPNOTFOUND)
                    throw;

                Process.Start(new ProcessStartInfo
                {
                    FileName = "rundll32.exe",
                    Arguments = $"shell32,OpenAs_RunDLL {website}"
                });
            }
        }

        public static Version GetVersionFromString(string version)
        {
            string numeric = ExtractNumericPart(version);
            return NormalizeVersion(new Version(numeric));
        }

        /// <summary>
        /// 拆出版本号的数字部分。兼容 "v1.1.0-beta.1"、"1.1beta1"、"1.1-beta" 等写法
        /// </summary>
        private static string ExtractNumericPart(string version)
        {
            if (version.StartsWith('v') || version.StartsWith('V'))
                version = version[1..];

            int idx = version.IndexOf('+'); // commit info
            if (idx != -1)
                version = version[..idx];

            int dash = version.IndexOf('-');
            if (dash != -1)
                version = version[..dash];

            int betaIdx = version.IndexOf("beta", StringComparison.OrdinalIgnoreCase);
            if (betaIdx != -1)
                version = version[..betaIdx];

            return version.Trim();
        }

        /// <summary>
        /// 把版本字符串拆成「四段标准版本号 + 预发布权重」。正式版权重为 int.MaxValue，
        /// beta 权重为 beta 序号（beta.1 -> 1，beta.2 -> 2），让 beta.1 能正确升级到 beta.2 和正式版
        /// </summary>
        private static (Version Version, int PreReleaseWeight) ParseForComparison(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.StartsWith('v') || s.StartsWith('V'))
                s = s[1..];

            int plus = s.IndexOf('+');
            if (plus != -1)
                s = s[..plus];

            int preWeight = int.MaxValue;

            int dash = s.IndexOf('-');
            if (dash != -1)
            {
                string pre = s[(dash + 1)..];
                s = s[..dash];
                preWeight = ParsePreReleaseWeight(pre);
            }
            else
            {
                int betaIdx = s.IndexOf("beta", StringComparison.OrdinalIgnoreCase);
                if (betaIdx != -1)
                {
                    string pre = s[betaIdx..];
                    s = s[..betaIdx];
                    preWeight = ParsePreReleaseWeight(pre);
                }
            }

            Version v = NormalizeVersion(new Version(s.Trim()));
            return (RemapLegacyVersion(v), preWeight);
        }

        private static int ParsePreReleaseWeight(string pre)
        {
            string digits = new string(pre.Where(char.IsDigit).ToArray());
            int n = 1;
            if (digits.Length > 0 && int.TryParse(digits, out int parsed))
                n = Math.Max(parsed, 1);

            if (pre.StartsWith("rc", StringComparison.OrdinalIgnoreCase))
                return 5000 + n;

            return Math.Min(n, 4999);
        }

        /// <summary>
        /// 历史版本重排：1.1 Beta 之前发布的是 3.0.1 ~ 3.7.1 系列（现已归档为 1.0.0 ~ 1.0.2）。
        /// 把 2.x 映射为 0.2.x、3.x 映射为 0.3.x，既能保留老 2.x / 3.x 之间的相对大小，
        /// 又能让已装的 3.7.1 用户正确升级到 1.0.x 和 1.1 Beta，不会误判「3.7 比 1.1 新」。
        /// </summary>
        private static Version RemapLegacyVersion(Version v)
        {
            if (v.Major is 2 or 3)
                return new Version(0, v.Major, v.Minor, v.Build);

            return v;
        }

        /// <summary>
        /// 统一补成 4 段版本号。3 段的 "3.5.0" 和 4 段的 "3.5.0.0" 语义上是同一个版本，
        /// 但 Version.CompareTo 会把缺省的 Revision 当成 -1，得出 3.5.0 &lt; 3.5.0.0，
        /// 自更新会因此把同一个版本当成新版本再「更新」一次
        /// </summary>
        public static Version NormalizeVersion(Version version)
            => new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

        /// <summary>
        /// 
        /// </summary>
        /// <param name="versionStr1"></param>
        /// <param name="versionStr2"></param>
        /// <returns>
        /// Result of System.Version.CompareTo <br />
        /// -1: version1 &lt; version2 <br />
        ///  0: version1 == version2 <br />
        ///  1: version1 &gt; version2
        /// </returns>
        public static VersionComparison CompareVersions(string versionStr1, string versionStr2)
        {
            try
            {
                var (version1, pre1) = ParseForComparison(versionStr1);
                var (version2, pre2) = ParseForComparison(versionStr2);

                int cmp = version1.CompareTo(version2);
                if (cmp == 0)
                    cmp = pre1.CompareTo(pre2);

                return cmp < 0 ? VersionComparison.LessThan : cmp > 0 ? VersionComparison.GreaterThan : VersionComparison.Equal;
            }
            catch (Exception)
            {
                // temporary diagnostic log for the issue described here:
                // https://github.com/bloxstraplabs/bloxstrap/issues/3193
                // the problem is that this happens only on upgrade, so my only hope of catching this is bug reports following the next release

                App.Logger.WriteLine("Utilities::CompareVersions", "An exception occurred when comparing versions");
                App.Logger.WriteLine("Utilities::CompareVersions", $"versionStr1={versionStr1} versionStr2={versionStr2}");

                throw;
            }
        }

        /// <summary>
        /// Parses the input version string and prints if fails
        /// </summary>
        public static Version? ParseVersionSafe(string versionStr)
        {
            const string LOG_IDENT = "Utilities::ParseVersionSafe";

            if (!Version.TryParse(versionStr, out Version? version))
            {
                App.Logger.WriteLine(LOG_IDENT, $"Failed to convert {versionStr} to a valid Version type.");
                return version;
            }

            return version;
        }

        public static string GetRobloxVersionStr(IAppData data)
        {
            string playerLocation = data.ExecutablePath;

            if (!File.Exists(playerLocation))
                return "";

            FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(playerLocation);

            if (versionInfo.ProductVersion is null)
                return "";

            return versionInfo.ProductVersion.Replace(", ", ".");
        }

        public static string GetRobloxVersionStr(bool studio)
        {
            IAppData data = studio ? new RobloxStudioData() : new RobloxPlayerData();

            return GetRobloxVersionStr(data);
        }

        public static Version? GetRobloxVersion(IAppData data)
        {
            string str = GetRobloxVersionStr(data);
            return ParseVersionSafe(str);
        }

        public static Process[] GetProcessesSafe()
        {
            const string LOG_IDENT = "Utilities::GetProcessesSafe";

            try
            {
                return Process.GetProcesses();
            }
            catch (ArithmeticException ex) // thanks microsoft
            {
                App.Logger.WriteLine(LOG_IDENT, $"Unable to fetch processes!");
                App.Logger.WriteException(LOG_IDENT, ex);
                return Array.Empty<Process>(); // can we retry?
            }
        }

        public static bool DoesMutexExist(string name)
        {
            try
            {
                Mutex.OpenExisting(name).Close();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void KillBackgroundUpdater()
        {
            using EventWaitHandle handle = new EventWaitHandle(false, EventResetMode.AutoReset, "Luckstrap-BackgroundUpdaterKillEvent");
            handle.Set();
        }
    }
}
