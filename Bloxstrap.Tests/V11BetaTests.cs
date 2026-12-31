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
