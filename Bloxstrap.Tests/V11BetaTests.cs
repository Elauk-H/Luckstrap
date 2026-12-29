using System.Text.Json;
using Bloxstrap.Enums;
using Bloxstrap.Models.Persistable;
using Xunit;

namespace Bloxstrap.Tests
{
    public class V11BetaTests
    {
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
