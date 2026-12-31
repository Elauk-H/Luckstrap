using System.Text.Json;
using Bloxstrap.Enums;
using Bloxstrap.Models.Persistable;
using Bloxstrap.UI.Elements.Settings;
using Bloxstrap.UI.Elements.Settings.Pages;
using Xunit;

namespace Bloxstrap.Tests
{
    public class V11BetaTests
    {
        [Theory]
        [InlineData(true, typeof(FastFlagEditorWarningPage))]
        [InlineData(false, typeof(FastFlagEditorPage))]
        public void EditorNavigation_RespectsWarningState(bool showWarning, System.Type expected)
        {
            Assert.Equal(expected, MainWindow.ResolveNavigationTarget(typeof(FastFlagEditorPage), showWarning));
            Assert.Equal(typeof(HomePage), MainWindow.ResolveNavigationTarget(typeof(HomePage), showWarning));
        }

        [Theory]
        [InlineData(typeof(AllSettingsPage), typeof(AllSettingsPage))]
        [InlineData(typeof(PerformancePage), typeof(PerformancePage))]
        [InlineData(typeof(FastFlagsPage), typeof(FastFlagsPage))]
        [InlineData(typeof(HomePage), typeof(HomePage))]
        [InlineData(null, typeof(FastFlagsPage))]
        [InlineData(typeof(FastFlagEditorWarningPage), typeof(FastFlagsPage))]
        [InlineData(typeof(FastFlagEditorPage), typeof(FastFlagsPage))]
        public void EditorWarning_ReturnsToOriginOrSafeFallback(System.Type? origin, System.Type expected)
        {
            Assert.Equal(expected, MainWindow.ResolveEditorWarningReturnTarget(origin));
        }

        [Fact]
        public void BuiltinProfiles_KeepTheirOrderAndFlagCounts()
        {
            var profiles = FastFlagProfileDefaults.GetBuiltinProfiles();
            Assert.Equal(FastFlagProfileDefaults.OrderedKeys, System.Linq.Enumerable.Select(profiles, p => FastFlagProfileDefaults.KeyOf(p.Name)));
            Assert.Equal("120", profiles[1].Flags["DFIntTaskSchedulerTargetFps"]);
            Assert.Single(profiles[1].Flags);
            Assert.Equal(7, profiles[3].Flags.Count);
            Assert.Equal(6, profiles[5].Flags.Count);
        }

        [Fact]
        public void Allowlist_MissingAndEmptyAreUnknown()
        {
            var flags = new System.Collections.Generic.HashSet<string>();
            Assert.Equal(Bloxstrap.Resources.Strings.Perf_Unknown, PerformancePage.AllowlistStatus("test", null));
            Assert.Equal(Bloxstrap.Resources.Strings.Perf_Unknown, PerformancePage.AllowlistStatus("test", flags));
            flags.Add("test");
            Assert.Equal(Bloxstrap.Resources.Strings.Perf_Allowed, PerformancePage.AllowlistStatus("test", flags));
            Assert.Equal(Bloxstrap.Resources.Strings.Perf_Blocked, PerformancePage.AllowlistStatus("other", flags));
        }

        [Fact]
        public void BackdropMode_DefaultsToLiquidGlass_AndPersistsRoundTrip()
        {
            var settings = new Settings();
            Assert.Equal(BackdropMode.LiquidGlass, settings.BackdropMode);

            settings.BackdropMode = BackdropMode.Mica;
            string json = JsonSerializer.Serialize(settings);
            var restored = JsonSerializer.Deserialize<Settings>(json);

            Assert.NotNull(restored);
            Assert.Equal(BackdropMode.Mica, restored!.BackdropMode);

            settings.BackdropMode = BackdropMode.Acrylic;
            json = JsonSerializer.Serialize(settings);
            restored = JsonSerializer.Deserialize<Settings>(json);
            Assert.Equal(BackdropMode.Acrylic, restored!.BackdropMode);

            settings.BackdropMode = BackdropMode.Solid;
            json = JsonSerializer.Serialize(settings);
            restored = JsonSerializer.Deserialize<Settings>(json);
            Assert.Equal(BackdropMode.Solid, restored!.BackdropMode);
        }

        [Fact]
        public void BackdropMode_UnknownNumericValueDeserializesWithoutCrash()
        {
            string json = "{\"BackdropMode\": 99}";
            var restored = JsonSerializer.Deserialize<Settings>(json);
            Assert.NotNull(restored);
            Assert.Equal((BackdropMode)99, restored!.BackdropMode);
        }
    }
}
