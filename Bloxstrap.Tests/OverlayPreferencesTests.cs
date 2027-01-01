using System.IO;
using System.Text;
using System.Text.Json;
using Bloxstrap.Models;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests
{
    public sealed class OverlayPreferencesTests : IDisposable
    {
        private const string Cap = "DFIntTaskSchedulerTargetFps";
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
        private string Settings => Path.Combine(_directory.FullName, "ClientAppSettings.json");

        public void Dispose() => _directory.Delete(recursive: true);

        private static FastFlagProfile Preset(string key) => FastFlagProfileDefaults.GetBuiltinProfiles()
            .Single(p => FastFlagProfileDefaults.KeyOf(p.Name) == key);

        [Fact]
        public void Read_MissingSettingsDoesNotCreateDirectoriesOrDefaults()
        {
            string path = Path.Combine(_directory.FullName, "ClientSettings", "ClientAppSettings.json");
            Assert.Empty(OverlayPreferences.Read(path));
            Assert.Empty(_directory.GetFileSystemInfos());

            var saved = OverlayPreferences.Save(path, null, 144);
            Assert.Single(saved);
            Assert.Equal("144", saved[Cap]);
            Assert.Equal(144, OverlayPreferences.ReadCap(OverlayPreferences.Read(path)));
        }

        [Theory]
        [InlineData("")]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("{\"X\":1,\"X\":2}")]
        [InlineData("{\"X\":1,\"\\u0058\":2}")]
        [InlineData("{\"X\":1,\" X \":2}")]
        [InlineData("{\" \":1}")]
        [InlineData("{\"X\":null}")]
        [InlineData("{\"Flags\":{\"X\":1}}")]
        [InlineData("{\"X\":[]}")]
        public void InvalidOrAmbiguousSettings_AreNeverReplaced(string input)
        {
            File.WriteAllText(Settings, input);
            Assert.Throws<InvalidDataException>(() => OverlayPreferences.Read(Settings));
            Assert.Throws<InvalidDataException>(() => OverlayPreferences.Save(Settings, null, 60));
            Assert.Equal(input, File.ReadAllText(Settings));
            Assert.Single(_directory.GetFiles());
        }

        [Theory]
        [InlineData(60, "60")]
        [InlineData(120, "120")]
        [InlineData(144, "144")]
        [InlineData(240, "240")]
        public void CapOnly_RereadsDiskPreservesOtherTypesAndBacksUpExactBytes(int cap, string expected)
        {
            File.WriteAllText(Settings, "{\"DFIntTaskSchedulerTargetFps\":165}");
            var stale = OverlayPreferences.Read(Settings);
            Assert.Equal(165, OverlayPreferences.ReadCap(stale));

            File.WriteAllText(Settings, "{\"FIntFoo\":3,\"FFlagBar\":true,\"Custom\":\"值\"}", Encoding.UTF8);
            byte[] original = File.ReadAllBytes(Settings);
            var saved = OverlayPreferences.Save(Settings, null, cap);

            Assert.Equal(expected, saved[Cap]);
            Assert.Equal("值", saved["Custom"]);
            Assert.Equal(original, File.ReadAllBytes(Settings + ".overlay.bak.lock"));
            using var document = JsonDocument.Parse(File.ReadAllBytes(Settings));
            var root = document.RootElement;
            Assert.Equal(4, root.EnumerateObject().Count());
            Assert.Equal(expected, root.GetProperty(Cap).GetString());
            Assert.Equal(3, root.GetProperty("FIntFoo").GetInt32());
            Assert.True(root.GetProperty("FFlagBar").GetBoolean());
            Assert.Equal("值", root.GetProperty("Custom").GetString());
        }

        [Fact]
        public void ProfileSwitch_RemovesRecognizedPresetAndRetainsCustomOverrides()
        {
            File.WriteAllText(Settings, "{\"FLogNetwork\":\"5\",\"FIntFoo\":\"42\"}");
            OverlayPreferences.Save(Settings, Preset("pro"), null);
            var saved = OverlayPreferences.Save(Settings, Preset("balanced"), null);

            Assert.Equal("120", saved[Cap]);
            Assert.Equal("5", saved["FLogNetwork"]);
            Assert.Equal("False", saved["FFlagHandleAltEnterFullscreenManually"]);
            Assert.Equal("42", saved["FIntFoo"]);
            Assert.DoesNotContain("FFlagDebugDisplayFPS", saved.Keys);
            Assert.DoesNotContain("FIntTerrainArraySliceSize", OverlayPreferences.Read(Settings).Keys);
            Assert.Equal(240, OverlayPreferences.ReadCap(OverlayPreferences.Read(Settings + ".overlay.bak.lock")));
        }

        [Fact]
        public void ExplicitCapWinsOverPresetAndZeroOnlyRemovesTheCap()
        {
            var saved = OverlayPreferences.Save(Settings, Preset("hq"), 144);
            Assert.Equal(144, OverlayPreferences.ReadCap(saved));
            var cleared = OverlayPreferences.Save(Settings, null, 0);
            Assert.DoesNotContain(Cap, cleared.Keys);
            Assert.Null(OverlayPreferences.ReadCap(OverlayPreferences.Read(Settings)));
            Assert.Equal(saved.Count - 1, cleared.Count);
            Assert.Equal("4", cleared["FIntDebugForceMSAASamples"]);
            Assert.DoesNotContain(Cap, OverlayPreferences.Save(Settings, Preset("eco"), 0).Keys);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(30)]
        [InlineData(165)]
        [InlineData(360)]
        public void UnsupportedCap_DoesNotApplyEvenPartOfTheRequest(int cap)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => OverlayPreferences.Save(Settings, Preset("pro"), cap));
            Assert.Empty(_directory.GetFiles());
        }

        [Fact]
        public void ClearingAbsentCap_DoesNotReplaceSettingsOrDiscardLastBackup()
        {
            File.WriteAllText(Settings, "{  }");
            File.WriteAllText(Settings + ".overlay.bak.lock", "previous");
            Assert.Empty(OverlayPreferences.Save(Settings, null, 0));
            Assert.Equal("{  }", File.ReadAllText(Settings));
            Assert.Equal("previous", File.ReadAllText(Settings + ".overlay.bak.lock"));
        }

        [Fact]
        public void CompetingOverlaySave_DoesNotTouchSettingsOrPreviousBackup()
        {
            File.WriteAllText(Settings, "{}");
            File.WriteAllText(Settings + ".overlay.bak.lock", "previous");
            using var busy = File.Open(Settings + ".overlay.lock", FileMode.CreateNew, FileAccess.Write, FileShare.None);
            Assert.ThrowsAny<IOException>(() => OverlayPreferences.Save(Settings, null, 60));
            Assert.Equal("{}", File.ReadAllText(Settings));
            Assert.Equal("previous", File.ReadAllText(Settings + ".overlay.bak.lock"));
        }

        [Fact]
        public void BusyDestination_LeavesOriginalAndCleansUpStagingFiles()
        {
            const string original = "{\"FIntFoo\":\"3\"}";
            File.WriteAllText(Settings, original);
            using (File.Open(Settings, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.ThrowsAny<IOException>(() => OverlayPreferences.Save(Settings, null, 120));

            Assert.Equal(original, File.ReadAllText(Settings));
            Assert.Single(_directory.GetFiles());
        }
    }
}
