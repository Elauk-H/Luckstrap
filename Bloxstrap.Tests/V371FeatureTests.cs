using System.Text.Json;
using Bloxstrap.Models.Persistable;
using Xunit;

namespace Bloxstrap.Tests
{
    public class V371FeatureTests
    {
        [Fact]
        public void FFlagAllowlistOverride_DefaultsToFalse_AndPersistsRoundTrip()
        {
            var settings = new Settings();
            Assert.False(settings.FFlagAllowlistOverride);

            settings.FFlagAllowlistOverride = true;
            string json = JsonSerializer.Serialize(settings);
            var restored = JsonSerializer.Deserialize<Settings>(json);

            Assert.NotNull(restored);
            Assert.True(restored!.FFlagAllowlistOverride);
        }
    }
}
