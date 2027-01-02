using System.IO;
using System.Text;
using Bloxstrap.Enums;
using Bloxstrap.Extensions;
using Bloxstrap.Models.Persistable;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class OverlayThemeSyncTests : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
        private string SettingsPath => Path.Combine(_directory.FullName, "Settings.json");

        public void Dispose() => _directory.Delete(recursive: true);

        [Theory]
        [InlineData(0, 0, Theme.Dark)]
        [InlineData(6, 59, Theme.Dark)]
        [InlineData(7, 0, Theme.Light)]
        [InlineData(18, 59, Theme.Light)]
        [InlineData(19, 0, Theme.Dark)]
        [InlineData(23, 59, Theme.Dark)]
        public void AutoDayNight_UsesLocalBoundariesWithoutReplacingManualPreset(int hour, int minute, Theme expected)
        {
            var settings = new Settings { Theme = Theme.Light, ThemeStyle = "Paper", AccentColor = "#0078D4" };
            var local = new DateTime(2026, 1, 1, hour, minute, 0, DateTimeKind.Local);
            Assert.True(settings.AutoDayNight);
            Assert.Equal((expected, expected.ToString()), ThemeEx.Resolve(settings, local, null));

            settings.AutoDayNight = false;
            Assert.Equal((Theme.Light, "Paper"), ThemeEx.Resolve(settings, local, null));
            Assert.Equal("#0078D4", settings.AccentColor);
        }

        [Theory]
        [InlineData(12, Theme.Default, Theme.Light)]
        [InlineData(0, Theme.Default, Theme.Dark)]
        [InlineData(0, Theme.Light, Theme.Light)]
        [InlineData(12, Theme.Dark, Theme.Dark)]
        public void ExplicitTemplateBeatsClockButNotHighContrast(int hour, Theme xml, Theme expected)
        {
            var settings = new Settings { AutoDayNight = true };
            var now = new DateTime(2027, 1, 2, hour, 0, 0);
            Assert.Equal(expected, ThemeEx.ResolveTemplate(xml, settings, now, null));
            Assert.Equal(Theme.Dark, ThemeEx.ResolveTemplate(xml, settings, now, Theme.Dark));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HighContrast_OverridesBothScheduleAndManualPalette(bool automatic)
        {
            var settings = new Settings { AutoDayNight = automatic, Theme = Theme.Dark, ThemeStyle = "Forest" };
            Assert.Equal((Theme.Light, "Light"), ThemeEx.Resolve(settings, new DateTime(2026, 1, 1, 23, 0, 0), Theme.Light));
        }

        [Theory]
        [InlineData("#005C4D", false)]
        [InlineData("#68D5C2", true)]
        [InlineData("#000000", false)]
        [InlineData("#FFFFFF", true)]
        public void AccentText_UsesContrastingForeground(string hex, bool blackText)
        {
            Assert.True(ThemeEx.TryParseAccent(hex, out var color));
            Assert.Equal(blackText, ThemeEx.UseBlackText(color));
        }

        [Fact]
        public async Task ApplyTo_OnlyRedrawsForExplicitAutoDayNightChanges()
        {
            var current = new Settings { Theme = Theme.Dark, ThemeStyle = "Forest", AccentColor = "#22C55E" };
            foreach (var (json, redraw, enabled) in new[]
            {
                ("{\"AutoDayNight\":false}", true, false),
                ("{}", false, false),
                ("{\"AutoDayNight\":false}", false, false),
                ("{\"AutoDayNight\":true}", true, true)
            })
            {
                File.WriteAllText(SettingsPath, json);
                var appearance = await OverlayThemeSync.ReadAsync(SettingsPath, CancellationToken.None);
                Assert.NotNull(appearance);
                Assert.Equal(redraw, appearance.ApplyTo(current));
                Assert.Equal(enabled, current.AutoDayNight);
                Assert.Equal(Theme.Dark, current.Theme);
                Assert.Equal("Forest", current.ThemeStyle);
                Assert.Equal("#22C55E", current.AccentColor);
            }
        }

        [Fact]
        public async Task ApplyTo_OnlyChangesAppearanceAndIgnoresRepeatedNotifications()
        {
            const string json = """
                {"Theme":2,"ThemeStyle":"Dark","AccentColor":"#4477AA","BackdropMode":2,
                 "GlassTintPercent":75,"GlassCardPercent":12,"ShowGameOverlay":false,
                 "Locale":"en-US","CustomIntegrations":"not an array"}
                """;
            File.WriteAllText(SettingsPath, json, Encoding.UTF8);
            var current = new Settings { Locale = "zh-CN", ShowGameOverlay = true };
            var appearance = await OverlayThemeSync.ReadAsync(SettingsPath, CancellationToken.None);

            Assert.NotNull(appearance);
            Assert.True(appearance.ApplyTo(current));
            Assert.Equal(Theme.Dark, current.Theme);
            Assert.Equal("Dark", current.ThemeStyle);
            Assert.Equal("#4477AA", current.AccentColor);
            Assert.Equal(BackdropMode.Acrylic, current.BackdropMode);
            Assert.Equal(75, current.GlassTintPercent);
            Assert.Equal(12, current.GlassCardPercent);
            Assert.True(current.ShowGameOverlay);
            Assert.Equal("zh-CN", current.Locale);
            Assert.False(appearance.ApplyTo(current));
            Assert.Equal(json, File.ReadAllText(SettingsPath));
            Assert.Single(_directory.GetFiles());
        }

        [Fact]
        public async Task ReadAsync_RetriesExclusiveLockAndReadsReplacementWithoutResettingMissingFields()
        {
            File.WriteAllText(SettingsPath, "{\"Theme\":1}");
            var current = new Settings { ThemeStyle = "Light", AccentColor = "#654321" };
            Task<OverlayThemeSync.Appearance?> pending;
            using (File.Open(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                pending = OverlayThemeSync.ReadAsync(SettingsPath, CancellationToken.None);
                Assert.False(pending.IsCompleted);
            }
            var first = await pending;
            Assert.NotNull(first);
            Assert.True(first.ApplyTo(current));
            Assert.Equal(Theme.Light, current.Theme);

            string temp = SettingsPath + ".tmp";
            File.WriteAllText(temp, """{"AccentColor":"","GlassCardPercent":123,"GlassTintPercent":-1}""");
            File.Replace(temp, SettingsPath, null);
            var next = await OverlayThemeSync.ReadAsync(SettingsPath, CancellationToken.None);
            Assert.NotNull(next);
            Assert.True(next.ApplyTo(current));
            Assert.Equal(Theme.Light, current.Theme);
            Assert.Equal("Light", current.ThemeStyle);
            Assert.Equal("", current.AccentColor);
            Assert.Equal(100, current.GlassCardPercent);
            Assert.Equal(0, current.GlassTintPercent);
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"ShowGameOverlay\":false}")]
        [InlineData("{\"Theme\":1234,\"BackdropMode\":-1}")]
        public async Task ApplyTo_NoValidAppearanceChangeDoesNotRequestRedraw(string json)
        {
            File.WriteAllText(SettingsPath, json);
            var current = new Settings { Theme = Theme.Dark, BackdropMode = BackdropMode.Solid };
            var appearance = await OverlayThemeSync.ReadAsync(SettingsPath, CancellationToken.None);
            Assert.NotNull(appearance);
            Assert.False(appearance.ApplyTo(current));
            Assert.Equal(Theme.Dark, current.Theme);
            Assert.Equal(BackdropMode.Solid, current.BackdropMode);
            Assert.True(current.ShowGameOverlay);
        }

        [Fact]
        public async Task ReadAsync_CancellingAnIncompleteSaveLeavesTheFileAlone()
        {
            File.WriteAllText(SettingsPath, "{\"Theme\":2,");
            using var cancellation = new CancellationTokenSource();
            var pending = OverlayThemeSync.ReadAsync(SettingsPath, cancellation.Token);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            Assert.Equal("{\"Theme\":2,", File.ReadAllText(SettingsPath));
            Assert.Single(_directory.GetFiles());
        }
    }
}
