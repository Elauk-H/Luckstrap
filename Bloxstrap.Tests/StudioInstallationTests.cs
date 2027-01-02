using System.IO;
using Bloxstrap.UI.Elements.Settings.Pages;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests;

public sealed class StudioInstallationTests : IDisposable
{
    private readonly DirectoryInfo _sandbox = Directory.CreateTempSubdirectory("ls-studio-");
    private string Managed => Path.Combine(_sandbox.FullName, "Luckstrap", "Versions");
    private string Official => Path.Combine(_sandbox.FullName, "Roblox", "Versions");
    private string State => Path.Combine(_sandbox.FullName, "RobloxState.json");
    private StudioInstallation? Detect() => StudioInstallation.Find(Managed, State, Official);
    public void Dispose() => _sandbox.Delete(true);

    // Structural fixture only. No executable instructions; the UI test observes status without launching Studio.
    internal static string CreateStudio(string versionsRoot, string version = "version-0123456789abcdef")
    {
        string directory = Directory.CreateDirectory(Path.Combine(versionsRoot, version)).FullName;
        File.WriteAllText(Path.Combine(directory, "AppSettings.xml"), "<Settings />");
        string exe = Path.Combine(directory, "RobloxStudioBeta.exe");
        using var writer = new BinaryWriter(File.Create(exe));
        writer.BaseStream.SetLength(1024);
        writer.Write((ushort)0x5a4d);
        writer.BaseStream.Position = 0x3c;
        writer.Write(0x80);
        writer.BaseStream.Position = 0x80;
        writer.Write(0x4550);
        writer.Write((ushort)0x8664);
        writer.Write((ushort)1);
        writer.BaseStream.Position = 0x94;
        writer.Write((ushort)240);
        writer.Write((ushort)0x22);
        writer.Write((ushort)0x20b);
        writer.BaseStream.Position = 0x98 + 16;
        writer.Write(0x1000); // Nominal entry location; the section is zero-filled test data only.
        writer.BaseStream.Position = 0x98 + 108;
        writer.Write(16);
        writer.BaseStream.Position = 0x98 + 240 + 8;
        writer.Write(512); writer.Write(0x1000); writer.Write(512); writer.Write(512);
        writer.BaseStream.Position = 0x98 + 240 + 36;
        writer.Write(0x60000020);
        return exe;
    }

    [Fact]
    public void DiscoversFinishedInstallAndRemovalWithoutCachedState()
    {
        Assert.Null(Detect());
        string exe = CreateStudio(Managed);
        var result = Detect();
        Assert.NotNull(result);
        Assert.True(result.IsManaged);
        Assert.Equal(exe, result.ExecutablePath);
        File.Delete(exe);
        Assert.Null(Detect());
    }

    [Fact]
    public void UsesCurrentOnDiskVersionAndRecoversFromStaleOrIncompleteState()
    {
        string old = CreateStudio(Managed, "version-1234567890abcdef");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
        string latest = CreateStudio(Managed);
        CreateStudio(Official);
        File.WriteAllText(State, """{"Studio":{"VersionGuid":"version-1234567890abcdef"}}""");
        Assert.Equal(old, Detect()?.ExecutablePath);
        File.WriteAllText(State, """{"Studio":{"VersionGuid":"version-0123456789abcdef"}}""");
        Assert.Equal(latest, Detect()?.ExecutablePath);
        File.WriteAllText(State, "{");
        Assert.Equal(latest, Detect()?.ExecutablePath);
        File.WriteAllText(State, """{"Studio":{"VersionGuid":"version-0000000000000000"}}""");
        Assert.Equal(latest, Detect()?.ExecutablePath);
    }

    [Fact]
    public void RejectsUnfinishedInstallAndStaleCleanupRemnants()
    {
        string exe = CreateStudio(Managed);
        string directory = Path.GetDirectoryName(exe)!;
        File.Delete(Path.Combine(directory, "AppSettings.xml"));
        Assert.Null(Detect());
        File.Move(exe, Path.Combine(directory, "StudioMCP.exe"));
        File.WriteAllText(Path.Combine(directory, "AppSettings.xml"), "<Settings />");
        Assert.Null(Detect());
    }

    [Fact]
    public void DoesNotFollowExternalVersionHintsOrSearchArbitraryDirectories()
    {
        string outside = CreateStudio(_sandbox.FullName);
        File.WriteAllText(State, System.Text.Json.JsonSerializer.Serialize(new { Studio = new { VersionGuid = Path.GetDirectoryName(outside) } }));
        CreateStudio(Managed, "backup");
        CreateStudio(Managed, "version-staging");
        CreateStudio(Path.Combine(Official, "Downloads"));
        Assert.Null(Detect());
    }

    [Theory]
    [InlineData("RobloxPlayerBeta.exe")]
    [InlineData("RobloxStudioLauncherBeta.exe")]
    [InlineData("RobloxStudioBeta.exe.bak")]
    public void DoesNotMistakeOtherProgramsForStudio(string name)
    {
        string exe = CreateStudio(Official);
        File.Move(exe, Path.Combine(Path.GetDirectoryName(exe)!, name));
        Assert.Null(Detect());
    }

    [Fact]
    public void SkipsDamagedPreferredBuildAndFallsBackToOfficialWhenManagedIsIncomplete()
    {
        string preferred = CreateStudio(Managed);
        File.WriteAllText(State, """{"Studio":{"VersionGuid":"version-0123456789abcdef"}}""");
        File.WriteAllText(preferred, "MZ");
        string other = CreateStudio(Managed, "version-0101010101010101");
        string official = CreateStudio(Official);
        Assert.Equal(other, Detect()?.ExecutablePath);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(other)!, "AppSettings.xml"), "");
        Assert.Equal(official, Detect()?.ExecutablePath);
    }

    [Fact]
    public void RejectsTruncatedExecutablesAndDlls()
    {
        string exe = CreateStudio(Official);
        using (var file = File.OpenWrite(exe))
        {
            file.Position = 0x97;
            file.WriteByte(0x20); // IMAGE_FILE_DLL
        }
        Assert.Null(Detect());
        exe = CreateStudio(Official);
        using (var file = File.OpenWrite(exe)) file.SetLength(512);
        Assert.Null(Detect());
        File.WriteAllText(exe, "MZ");
        Assert.Null(Detect());
        File.WriteAllText(exe, "");
        Assert.Null(Detect());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OfficialInstallationAlwaysLaunchesDirectlyIncludingLocalPlaces(bool updates)
    {
        string exe = CreateStudio(Official);
        var studio = Detect();
        Assert.NotNull(studio);
        Assert.False(studio.IsManaged);
        var info = StudioPage.BuildStartInfo("Luckstrap.exe", studio, updates);
        Assert.Equal(exe, info.FileName);
        Assert.Empty(info.ArgumentList);
        const string place = @"C:\Studio projects\test place.rbxl";
        var edit = StudioPage.BuildStartInfo("Luckstrap.exe", studio, updates, place);
        Assert.Equal(exe, edit.FileName);
        Assert.Equal(new[] { "-task", "EditFile", "-localPlaceFile", place }, edit.ArgumentList);
    }

    [Fact]
    public void ManagedInstallationHonorsUpdateSettingAndMissingUsesInstall()
    {
        const string place = @"C:\Studio projects\test.rbxlx";
        var missing = StudioPage.BuildStartInfo("Luckstrap.exe", Detect(), false);
        Assert.Equal("Luckstrap.exe", missing.FileName);
        Assert.Equal("-studio", Assert.Single(missing.ArgumentList));
        string exe = CreateStudio(Managed);
        Assert.Equal(exe, StudioPage.BuildStartInfo("Luckstrap.exe", Detect(), false).FileName);
        var managed = StudioPage.BuildStartInfo("Luckstrap.exe", Detect(), true, place);
        Assert.Equal("Luckstrap.exe", managed.FileName);
        Assert.Equal(new[] { "-studio", place }, managed.ArgumentList);
    }
}
