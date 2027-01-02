using System.IO;
using System.Text;
using Bloxstrap.Enums;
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
