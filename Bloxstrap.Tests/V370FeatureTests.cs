using System.Net;
using System.Net.Http;
using System.IO;
using System.Text;
using System.Text.Json;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests
{
    public class V370FeatureTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "LuckstrapTests", Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
        }

        private static string BuildPayload(IEnumerable<string> flags)
        {
            string inner = JsonSerializer.Serialize(new { Allowed = flags.ToArray() });
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(inner));
            return JsonSerializer.Serialize(new { applicationSettings = new Dictionary<string, string> { ["DFStringAllowedPublicFlags"] = b64 } });
        }

        [Fact]
        public void Allowlist_ParsePayload_ExtractsFlagNames()
        {
            var flags = new[] { "FFlagDebugGraphicsPreferD3D11", "DFIntTextureQualityOverride" };
            var parsed = RobloxFastFlagAllowlist.ParsePayload(BuildPayload(flags));
            Assert.NotNull(parsed);
            Assert.Equal(2, parsed!.Count);
            Assert.Contains("FFlagDebugGraphicsPreferD3D11", parsed);
        }

        [Fact]
        public void Allowlist_ParsePayload_RejectsBadData()
        {
            Assert.Null(RobloxFastFlagAllowlist.ParsePayload(null));
            Assert.Null(RobloxFastFlagAllowlist.ParsePayload("not json"));
            Assert.Null(RobloxFastFlagAllowlist.ParsePayload("{\"applicationSettings\":{}}"));
            Assert.Null(RobloxFastFlagAllowlist.ParsePayload(BuildPayload(Array.Empty<string>())));
        }

        [Fact]
        public void Allowlist_IsAllowed_TreatsNullListAsAllAllowed()
        {
            Assert.True(RobloxFastFlagAllowlist.IsAllowed("DFIntTaskSchedulerTargetFps", null));
            var allow = new HashSet<string>(StringComparer.Ordinal) { "DFIntTextureQualityOverride" };
            Assert.True(RobloxFastFlagAllowlist.IsAllowed("DFIntTextureQualityOverride", allow));
            Assert.False(RobloxFastFlagAllowlist.IsAllowed("DFIntTaskSchedulerTargetFps", allow));
        }

        private sealed class FakeHandler : HttpMessageHandler
        {
            public Func<HttpResponseMessage> Responder { get; set; } = () => new HttpResponseMessage(HttpStatusCode.OK);
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(Responder());
        }

        [Fact]
        public async Task Allowlist_Refresh_FallsBackToCacheAndKeepsGoodDataOnFailure()
        {
            string cachePath = Path.Combine(_tempDir, "allowlist.json");
            var flags = new[] { "DFIntTextureQualityOverride", "FFlagHandleAltEnterFullscreenManually" };

            using var http = new HttpClient(new FakeHandler { Responder = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(BuildPayload(flags)) } });
            var ok = await RobloxFastFlagAllowlist.RefreshAsync(http, cachePath, force: true);
            Assert.True(ok.Online);
            Assert.Equal(2, ok.Count);
            Assert.True(File.Exists(cachePath));

            // Next request fails with HTTP 500: must keep cached list intact
            using var failHttp = new HttpClient(new FakeHandler { Responder = () => new HttpResponseMessage(HttpStatusCode.InternalServerError) });
            var fallback = await RobloxFastFlagAllowlist.RefreshAsync(failHttp, cachePath, force: true);
            Assert.False(fallback.Online);
            Assert.Equal(2, fallback.Count);

            var loaded = RobloxFastFlagAllowlist.LoadCache(cachePath);
            Assert.NotNull(loaded);
            Assert.Contains("DFIntTextureQualityOverride", loaded!);
        }

        [Fact]
        public void LegacyImport_MergesFlagsAndCopiesModsWithoutOverwritingUserFiles()
        {
            string local = Path.Combine(_tempDir, "Local");
            string core = Path.Combine(local, "Corestrap");
            string target = Path.Combine(local, "Luckstrap");

            Directory.CreateDirectory(Path.Combine(core, "Modifications", "ClientSettings"));
            Directory.CreateDirectory(Path.Combine(core, "Modifications", "content", "sounds"));
            File.WriteAllText(Path.Combine(core, "Modifications", "ClientSettings", "ClientAppSettings.json"),
                "{\"DFIntTextureQualityOverride\":\"2\",\"CustomFlagA\":123,\"MyBool\":true}");
            File.WriteAllText(Path.Combine(core, "Modifications", "content", "sounds", "custom.ogg"), "sound-data");
            // A file that already exists in target must NOT be overwritten
            File.WriteAllText(Path.Combine(core, "Modifications", "content", "existing.png"), "from-source");

            Directory.CreateDirectory(Path.Combine(target, "Modifications", "content"));
            File.WriteAllText(Path.Combine(target, "Modifications", "content", "existing.png"), "user-own-version");

            var detected = LegacyConfigImporter.DetectSources(local, target);
            Assert.Single(detected);

            var live = new Dictionary<string, string>(StringComparer.Ordinal) { ["DFIntTextureQualityOverride"] = "1", ["KeepMe"] = "x" };
            var result = LegacyConfigImporter.RunImport(detected, target, live);

            Assert.Equal(2, result.FlagsAdded);   // CustomFlagA, MyBool
            Assert.Equal(1, result.FlagsUpdated); // DFIntTextureQualityOverride -> 2
            Assert.Equal("2", live["DFIntTextureQualityOverride"]);
            Assert.Equal("123", live["CustomFlagA"]);
            Assert.Equal("true", live["MyBool"]);
            Assert.Equal("x", live["KeepMe"]);
            Assert.Equal(1, result.ModFilesCopied);
            Assert.Equal(1, result.ModFilesSkipped);
            Assert.False(File.Exists(Path.Combine(target, "Modifications", "ClientSettings", "ClientAppSettings.json")));
            Assert.Equal("user-own-version", File.ReadAllText(Path.Combine(target, "Modifications", "content", "existing.png")));
            Assert.True(File.Exists(Path.Combine(target, "Modifications", "content", "sounds", "custom.ogg")));
        }

        [Fact]
        public void NetworkConflict_Checker_DetectsOnlyRobloxHostsOverrides()
        {
            const string hosts = @"
# 127.0.0.1 www.roblox.com (commented out)
127.0.0.1 roblox.com
0.0.0.0   setup.rbxcdn.com # inline comment
10.0.0.1  myproxy.local
127.0.0.1 SUB.RBXCDN.COM
";
            var entries = NetworkConflictChecker.FindRobloxHostsEntries(hosts);
            Assert.Equal(3, entries.Count);
            Assert.Contains("127.0.0.1 roblox.com", entries);
            Assert.Contains("0.0.0.0 setup.rbxcdn.com", entries);
            Assert.Contains("127.0.0.1 sub.rbxcdn.com", entries);
        }
    }
}
