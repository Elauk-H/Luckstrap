using System.Reflection.PortableExecutable;

namespace Bloxstrap.Utility;

internal sealed record StudioInstallation(string ExecutablePath, bool IsManaged)
{
    private const string StudioName = "RobloxStudioBeta.exe";
    internal string Folder => Path.GetDirectoryName(ExecutablePath)!;

    internal static StudioInstallation? Find()
    {
        var official = new[] { Paths.LocalAppData, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }
            .Where(Path.IsPathFullyQualified)
            .Select(root => Path.Combine(root, "Roblox", "Versions"))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return Find(Paths.Versions, App.RobloxState.FileLocation, official.ToArray());
    }

    internal static StudioInstallation? Find(string managedRoot, string stateFile, params string[] officialRoots)
    {
        var managed = FindVersion(managedRoot, true, ReadVersion(stateFile));
        if (managed is not null) return managed;
        foreach (string root in officialRoots)
        {
            var official = FindVersion(root, false, null);
            if (official is not null) return official;
        }
        return null;
    }

    // 安装由另一个进程完成。只读取磁盘的版本提示，不调用会回写损坏配置的 JsonManager.Load。
    private static string? ReadVersion(string stateFile)
    {
        if (!Path.IsPathFullyQualified(stateFile)) return null;
        try
        {
            using var stream = File.Open(stateFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("Studio", out var studio)
                && studio.ValueKind == JsonValueKind.Object && studio.TryGetProperty("VersionGuid", out var version)
                && version.ValueKind == JsonValueKind.String)
                return version.GetString();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return null;
    }

    private static StudioInstallation? FindVersion(string root, bool managed, string? preferred)
    {
        if (!Path.IsPathFullyQualified(root)) return null;
        try
        {
            var versions = new DirectoryInfo(root);
            if (!versions.Exists || versions.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || versions.Parent?.Attributes.HasFlag(FileAttributes.ReparsePoint) == true) return null;

            // 版本提示只用于排序，不能用配置中的字符串拼接可执行文件路径。
            var candidates = versions.EnumerateDirectories("version-*")
                .Where(dir => !dir.Attributes.HasFlag(FileAttributes.ReparsePoint)
                    && Regex.IsMatch(dir.Name, @"^version-[0-9a-fA-F]{16}\z", RegexOptions.CultureInvariant))
                .Select(dir => new FileInfo(Path.Combine(dir.FullName, StudioName)))
                .Where(file => file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .OrderByDescending(file => String.Equals(file.Directory!.Name, preferred, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(file => file.LastWriteTimeUtc);

            foreach (var file in candidates)
            {
                // 托管安装在全部包解压完成后才写入 AppSettings.xml，跳过解压中的版本和清理残留。
                if (managed && new FileInfo(Path.Combine(file.DirectoryName!, "AppSettings.xml")) is not { Exists: true, Length: > 0 })
                    continue;
                if (IsStudioExecutable(file.FullName)) return new(file.FullName, managed);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private static bool IsStudioExecutable(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length < 64) return false;
            var headers = new PEHeaders(stream);
            if (headers.PEHeader is null || headers.IsDll || headers.SectionHeaders.IsEmpty
                || !headers.CoffHeader.Characteristics.HasFlag(Characteristics.ExecutableImage))
                return false;

            var entry = headers.PEHeader.AddressOfEntryPoint;
            if (entry <= 0 || headers.SectionHeaders.Any(s => s.SizeOfRawData < 0 || s.PointerToRawData < 0 ||
                    (long)s.PointerToRawData + s.SizeOfRawData > stream.Length) ||
                !headers.SectionHeaders.Any(s => s.SectionCharacteristics.HasFlag(SectionCharacteristics.MemExecute) &&
                    entry >= s.VirtualAddress && (long)entry - s.VirtualAddress < s.SizeOfRawData)) return false;
            string? original = FileVersionInfo.GetVersionInfo(path).OriginalFilename;
            return String.IsNullOrWhiteSpace(original) || String.Equals(original, StudioName, StringComparison.OrdinalIgnoreCase)
                || String.Equals(original, "RobloxStudio.exe", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException
            or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
