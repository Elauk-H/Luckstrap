using System.IO;
using Bloxstrap.Models;
using Bloxstrap.UI.Elements.Settings.Pages;
using Xunit;

namespace Bloxstrap.Tests
{
    public class ProfileRegressionTests
    {
        private static FastFlagProfile Preset(string key) => FastFlagProfileDefaults.GetBuiltinProfiles()
            .Single(p => FastFlagProfileDefaults.KeyOf(p.Name) == key);

        [Fact]
        public void SwitchingFromProToBalanced_RemovesOldPresetButPreservesCustomFlags()
        {
            var current = Preset("pro").Flags.ToDictionary(p => p.Key, p => (object)p.Value);
            current["FIntFontSizePadding"] = "12";
            current["FLogNetwork"] = "5";
            current["FFlagHandleAltEnterFullscreenManually"] = "True";

            // 竞技包含低配的全部参数，不能按列表顺序误选低配。
            Assert.Equal(Preset("pro").Name, FastFlagProfileDefaults.MatchBuiltin(current)?.Name);
            var next = FastFlagProfileDefaults.BuildFlags(Preset("balanced"), current, replaceAll: false);

            Assert.Equal("120", next["DFIntTaskSchedulerTargetFps"]);
            Assert.False(next.ContainsKey("FFlagDebugDisplayFPS"));
            Assert.False(next.ContainsKey("FIntTerrainArraySliceSize"));
            Assert.Equal("12", next["FIntFontSizePadding"]);
            Assert.Equal("5", next["FLogNetwork"]);
            Assert.Equal("True", next["FFlagHandleAltEnterFullscreenManually"]);
            Assert.Equal("240", current["DFIntTaskSchedulerTargetFps"]);
        }

        [Theory]
        [InlineData("balanced", "120")]
        [InlineData("low", "165")]
        public void SwitchingFromProWithEditedFps_RemovesDisplayFlagAndKeepsUnspecifiedOverrides(string target, string expectedFps)
        {
            var current = Preset("pro").Flags.ToDictionary(p => p.Key, p => (object)p.Value);
            current["DFIntTaskSchedulerTargetFps"] = "165";
            current["FIntDebugForceMSAASamples"] = "4";
            current["FIntFontSizePadding"] = "12";

            Assert.Equal(Preset("pro").Name, FastFlagProfileDefaults.MatchBuiltin(current)?.Name);
            var next = FastFlagProfileDefaults.BuildFlags(Preset(target), current, replaceAll: false);

            Assert.False(next.ContainsKey("FFlagDebugDisplayFPS"));
            Assert.Equal(expectedFps, next["DFIntTaskSchedulerTargetFps"]);
            Assert.Equal("4", next["FIntDebugForceMSAASamples"]);
            Assert.Equal("12", next["FIntFontSizePadding"]);
            Assert.Equal("165", current["DFIntTaskSchedulerTargetFps"]);
        }

        [Fact]
        public void LowWithCustomDisplayButNoFps_IsNotTreatedAsPro()
        {
            var current = Preset("low").Flags.ToDictionary(p => p.Key, p => (object)p.Value);
            current["FFlagDebugDisplayFPS"] = "True";

            Assert.Equal(Preset("low").Name, FastFlagProfileDefaults.MatchBuiltin(current)?.Name);
            var next = FastFlagProfileDefaults.BuildFlags(Preset("balanced"), current, replaceAll: false);
            Assert.Equal("True", next["FFlagDebugDisplayFPS"]);
        }

        [Fact]
        public void ApplyingToCustomFlags_PreservesUnrelatedOverridesAndAddsMissingDefaults()
        {
            var current = new Dictionary<string, object> { ["DFIntTaskSchedulerTargetFps"] = "165", ["FIntDebugForceMSAASamples"] = "2" };
            Assert.Null(FastFlagProfileDefaults.MatchBuiltin(current));
            var next = FastFlagProfileDefaults.BuildFlags(Preset("low"), current, replaceAll: false);
            Assert.Equal("165", next["DFIntTaskSchedulerTargetFps"]);
            Assert.Equal("2", next["FIntDebugForceMSAASamples"]);
            Assert.Equal("0", next["FIntRenderShadowIntensity"]);
            Assert.Equal("7", next["FLogNetwork"]);
            Assert.Equal("False", next["FFlagHandleAltEnterFullscreenManually"]);
        }

        [Fact]
        public void ConfirmedFullReplacement_UsesProfileValuesAndDropsAbsentKeys()
        {
            var current = new Dictionary<string, object> { ["FIntFontSizePadding"] = "12" };
            var profile = new FastFlagProfile { Flags = { ["FLogNetwork"] = "6" } };
            var next = FastFlagProfileDefaults.BuildFlags(profile, current, replaceAll: true);
            Assert.False(next.ContainsKey("FIntFontSizePadding"));
            Assert.Equal("6", next["FLogNetwork"]);
            Assert.Equal("False", next["FFlagHandleAltEnterFullscreenManually"]);
        }

        [Fact]
        public void DraftChanges_DetectsEditsAndInvalidRowsButIgnoresSortingAndRevertedEdits()
        {
            var saved = new FastFlagProfile { Name = "Test", Note = "Note", Flags = { ["A"] = "1", ["B"] = "2" } };
            FastFlagRow[] rows = [new() { Name = "B", Value = "2" }, new() { Name = "A", Value = "1" }];

            Assert.False(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "Note", rows));
            Assert.True(FastFlagProfilesPage.HasDraftChanges(saved, "", "Note", rows));
            Assert.True(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "New", rows));
            Assert.True(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "Note", [rows[0]]));
            Assert.True(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "Note", [.. rows, new FastFlagRow()]));
            Assert.True(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "Note", [rows[0], rows[0]]));
            rows[0].Value = "3";
            Assert.True(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "Note", rows));
            rows[0].Value = "2";
            Assert.False(FastFlagProfilesPage.HasDraftChanges(saved, "Test", "Note", rows));
        }

        [Theory]
        [InlineData(" ")]
        [InlineData(" foo ")]
        [InlineData("  FOO")]
        public void Draft_RejectsBlankOrDuplicateProfileNames(string name)
        {
            Assert.Throws<InvalidDataException>(() => FastFlagProfilesPage.CreateDraft(name, "", ["Foo"], []));
        }

        [Theory]
        [InlineData("  ")]
        [InlineData(" FIntFoo ")]
        public void Draft_RejectsMissingAndRepeatedKeysInsteadOfLosingRows(string name)
        {
            FastFlagRow[] rows = [new() { Name = "FIntFoo", Value = "1" }, new() { Name = name, Value = "2" }];
            Assert.Throws<InvalidDataException>(() => FastFlagProfilesPage.CreateDraft("Test", "", [], rows));
        }

        [Fact]
        public void Draft_CapturesLatestRowAndMetadataWithoutSharingMutableRows()
        {
            var row = new FastFlagRow { Name = " FIntFoo ", Value = " 2 " };
            var draft = FastFlagProfilesPage.CreateDraft(" New ", " Note ", [], [row]);
            row.Value = "3";
            Assert.Equal("New", draft.Name);
            Assert.Equal("Note", draft.Note);
            Assert.Equal("2", draft.Flags["FIntFoo"]);
        }

        [Theory]
        [InlineData("{\"FIntFoo\":1,\" FIntFoo \":2}")]
        [InlineData("{\"Flags\":{\" \":true}}")]
        [InlineData("{\"Name\":\"broken\",\"Flags\":null}")]
        public void Import_RejectsAmbiguousOrInvalidFlagSets(string json)
        {
            Assert.Throws<InvalidDataException>(() => FastFlagProfilesPage.ParseProfile(json, "Test"));
        }

        private sealed class FailingManager(bool throws) : FastFlagManager
        {
            public override string FileLocation => "test.json";
            public override void Save()
            {
                if (throws)
                    throw new IOException();
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FailedApply_RestoresUnsavedFlagsAndOriginalSnapshot(bool throws)
        {
            var manager = new FailingManager(throws);
            manager.Prop["FIntFoo"] = "updated";
            manager.OriginalProp["FIntFoo"] = "old";
            Assert.Throws<IOException>(() => FastFlagProfileDefaults.SaveFlags(manager, new() { ["FIntOther"] = "1" }));
            Assert.Equal("updated", manager.Prop["FIntFoo"]);
            Assert.Equal("old", manager.OriginalProp["FIntFoo"]);
            Assert.True(manager.Changed);
        }

        [Fact]
        public void Seeding_DoesNotReplaceExistingCustomFileAtBuiltinPath()
        {
            var dir = Directory.CreateTempSubdirectory();
            try
            {
                string path = Path.Combine(dir.FullName, FastFlagProfileDefaults.SanitizeFileName(Preset("balanced").Name) + ".json");
                const string custom = "{\"Name\":\"Mine\",\"Flags\":{\"FIntFoo\":\"42\"}}";
                File.WriteAllText(path, custom);
                FastFlagProfileDefaults.SeedProfiles(dir.FullName);
                Assert.Equal(custom, File.ReadAllText(path));
            }
            finally
            {
                dir.Delete(recursive: true);
            }
        }
    }
}
