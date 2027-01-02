using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Bloxstrap.Utility
{
    internal static class Filesystem
    {
        internal static long GetFreeDiskSpace(string path)
        {
            if (String.IsNullOrEmpty(path))
                return -1;

            string fullPath;

            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception)
            {
                fullPath = path;
            }

            long freeSpace = -1;
            int matchedLength = 0;

            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        // 取最长匹配，避免把 C:\ 当成 C:\Users\... 的归属盘
                        if (!fullPath.StartsWith(drive.Name, StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (drive.Name.Length <= matchedLength)
                            continue;

                        // 读卡器、断开的网络盘在这里会抛 IOException
                        freeSpace = drive.AvailableFreeSpace;
                        matchedLength = drive.Name.Length;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        App.Logger.WriteLine("Filesystem::GetFreeDiskSpace", $"Could not read free space of {drive.Name}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("Filesystem::GetFreeDiskSpace", "Could not enumerate drives");
                App.Logger.WriteException("Filesystem::GetFreeDiskSpace", ex);

                return -1;
            }

            return freeSpace;
        }

        internal static void AssertReadOnly(string filePath)
        {
            var fileInfo = new FileInfo(filePath);

            if (!fileInfo.Exists || !fileInfo.IsReadOnly)
                return;

            fileInfo.IsReadOnly = false;
            App.Logger.WriteLine("Filesystem::AssertReadOnly", $"The following file was set as read-only: {filePath}");
        }

        internal static void AssertReadOnlyDirectory(string directoryPath)
        {
            var directory = new DirectoryInfo(directoryPath) { Attributes = FileAttributes.Normal };

            foreach (var info in directory.GetFileSystemInfos("*", SearchOption.AllDirectories))
                info.Attributes = FileAttributes.Normal;

            App.Logger.WriteLine("Filesystem::AssertReadOnlyDirectory", $"The following directory was set as read-only: {directoryPath}");
        }

        /// <summary>
        /// 把多文件发布（框架依赖 + 压缩）的整份输出搬进目标目录。
        /// 光复制 exe 是装不好的 —— 旁边那堆 dll 才是它的依赖
        /// </summary>
        internal static void CopyPayloadFolder(string sourceDir, string targetDir)
        {
            string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceDir));
            string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDir));
            if (String.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) return;
            var files = GetPayload(source).OrderBy(name => name.Equals("Luckstrap.exe", StringComparison.OrdinalIgnoreCase)).ToArray();
            Directory.CreateDirectory(destination);
            var staged = Directory.CreateTempSubdirectory("luckstrap-copy-");
            var changed = new Stack<(string File, string? Backup)>();
            bool keepBackup = false;
            try
            {
                // Retire only verified files not in the incoming manifest. The same rollback stack
                // protects a Desktop -> Lite-folder migration if a replacement is locked.
                var incoming = files.ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var name in RetirePrevious(destination, incoming))
                {
                    var old = Path.Combine(destination, name);
                    var saved = Path.Combine(staged.FullName, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    File.Copy(old, saved);
                    if (!SameContent(old, saved)) throw new IOException(name);
                    File.Delete(old);
                    changed.Push((old, saved));
                }
                foreach (var relative in files)
                {
                    string target = Path.Combine(destination, relative);
                    var parent = Path.GetDirectoryName(target)!;
                    if (Directory.Exists(parent) && File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint))
                        throw new IOException("Unexpected link in installation folder");
                    string file = Path.Combine(source, relative);
                    string? backup = null;
                    if (File.Exists(target))
                    {
                        if (SameContent(file, target)) continue;
                        backup = Path.Combine(staged.FullName, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                        File.Copy(target, backup);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string pending = target + "." + Guid.NewGuid().ToString("N") + ".new";
                    try
                    {
                        File.Copy(file, pending);
                        if (!SameContent(pending, file)) throw new IOException(relative);
                        File.Move(pending, target, true);
                        changed.Push((target, backup));
                    }
                    finally { if (File.Exists(pending)) File.Delete(pending); }
                }
            }
            catch
            {
                while (changed.TryPop(out var change))
                {
                    try
                    {
                        if (change.Backup is null) File.Delete(change.File);
                        else File.Copy(change.Backup, change.File, true);
                    }
                    catch (Exception ex)
                    {
                        keepBackup = true;
                        App.Logger.WriteLine("Payload", $"Recovery files: {staged.FullName} ({ex.GetType().Name})");
                    }
                }
                throw;
            }
            finally
            {
                if (!keepBackup) try { staged.Delete(true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        // A single-file apphost must not inherit the previous folder's hostfxr or application DLLs.
        // Keep one recoverable directory per conversion. Never treat arbitrary user files as payload.
        internal static void InstallSingleFile(string source, string destination)
        {
            var root = Path.GetDirectoryName(Path.GetFullPath(destination))!;
            string pending = destination + "." + Guid.NewGuid().ToString("N") + ".new";
            var retire = RetirePrevious(root);
            InstallStagedFile(source, destination, root, pending, retire);
        }

        private static List<string> RetirePrevious(string root, HashSet<string>? replacements = null)
        {
            var manifest = Path.Combine(root, "Luckstrap.payload");
            var retire = new List<string>();
            if (File.Exists(manifest))
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadLines(manifest))
                {
                    if (line.Length < 67 || line.Substring(64,2) != "  " || !line[..64].All(Uri.IsHexDigit))
                        throw new IOException("Invalid previous desktop manifest");
                    string name = line[66..].Replace('/', Path.DirectorySeparatorChar);
                    if (!Allowed(name) || !names.Add(name)) throw new IOException("Invalid desktop component");
                    if (name.Contains(Path.DirectorySeparatorChar) && !Regex.IsMatch(name, @"^[a-zA-Z]{2,3}(?:-[a-zA-Z0-9]{2,8})*\\[^\\]+\.resources\.dll$", RegexOptions.IgnoreCase))
                        throw new IOException("Unexpected locale folder");
                    if (name.Equals("Luckstrap.exe", StringComparison.OrdinalIgnoreCase) || replacements?.Contains(name) == true) continue;
                    string old = Path.Combine(root, name);
                    if (!File.Exists(old)) continue;
                    if (File.GetAttributes(old).HasFlag(FileAttributes.ReparsePoint) ||
                        File.GetAttributes(Path.GetDirectoryName(old)!).HasFlag(FileAttributes.ReparsePoint))
                        throw new IOException("Unexpected link in desktop components");
                    if (Integrations.UpdateService.VerifyChecksum(old, line[..64])) retire.Add(name);
                    else if (name is "hostfxr.dll" or "hostpolicy.dll" or "coreclr.dll" or "Luckstrap.dll")
                        throw new IOException("Desktop runtime modified. Repair with the complete desktop ZIP first.");
                }
                if (!names.Contains("Luckstrap.exe") || !names.Contains("Luckstrap.dll")) throw new IOException("Incomplete desktop manifest");
                if (replacements?.Contains("Luckstrap.payload") != true) retire.Add("Luckstrap.payload");
            }
            else if (replacements is null && File.Exists(Path.Combine(root, "Luckstrap.dll")) && File.Exists(Path.Combine(root, "Luckstrap.deps.json")))
            {
                // Legacy Lite folder builds lack a manifest; only retire the known entry files.
                retire.AddRange(new[] { "Luckstrap.dll", "Luckstrap.deps.json", "Luckstrap.runtimeconfig.json" }
                    .Where(n => File.Exists(Path.Combine(root, n))));
            }
            return retire;
        }

        private static void InstallStagedFile(string source, string destination, string root, string pending, List<string> retire)
        {
            var moved = new Stack<(string Old, string Saved)>();
            try
            {
                File.Copy(source, pending);
                if (!SameContent(source, pending)) throw new IOException("Launcher staging failed");
                if (retire.Count == 0) { File.Move(pending, destination, true); return; }
                string backup = Directory.CreateDirectory(Path.Combine(root, "PreviousDesktop-" + Guid.NewGuid().ToString("N"))).FullName;
                foreach (string name in retire)
                {
                    string old = Path.Combine(root, name), saved = Path.Combine(backup, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    File.Move(old, saved);
                    moved.Push((old, saved));
                }
                if (File.Exists(destination)) File.Replace(pending, destination, Path.Combine(backup, "Luckstrap.exe"));
                else File.Move(pending, destination);
            }
            catch
            {
                while (moved.TryPop(out var item))
                {
                    try { File.Move(item.Saved, item.Old); }
                    catch (Exception ex) { App.Logger.WriteLine("Upgrade", $"Recovery copy: {item.Saved} ({ex.GetType().Name})"); }
                }
                throw;
            }
            finally { try { File.Delete(pending); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        private static bool SameContent(string a, string b)
        {
            using var left = File.OpenRead(a);
            using var right = File.OpenRead(b);
            return left.Length == right.Length && System.Security.Cryptography.SHA256.HashData(left)
                .SequenceEqual(System.Security.Cryptography.SHA256.HashData(right));
        }

        internal static string StageDesktopUpdate(string archive, string expectedHash)
        {
            using var input = File.OpenRead(archive);
            if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Desktop package checksum mismatch");
            input.Position = 0;
            using var zip = new System.IO.Compression.ZipArchive(input, System.IO.Compression.ZipArchiveMode.Read);
            string root = Path.Combine(Path.GetDirectoryName(archive)!, "Desktop-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                long remaining = 512L * 1024 * 1024;
                if (zip.Entries.Count > 2000) throw new IOException("Too many package components");
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    if ((name != "Luckstrap.payload" && !Allowed(name)) || (remaining -= entry.Length) < 0)
                        throw new IOException("Unexpected desktop component");
                    string destination = Path.Combine(root, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    using var output = File.Open(destination, FileMode.CreateNew, FileAccess.Write);
                    using var source = entry.Open();
                    source.CopyTo(output);
                }
                if (!File.Exists(Path.Combine(root, "Luckstrap.payload")) || GetPayload(root).Count() != zip.Entries.Count)
                    throw new IOException("Desktop manifest mismatch");
                return Path.Combine(root, "Luckstrap.exe");
            }
            catch
            {
                try { Directory.Delete(root, true); } catch (Exception) { /* Only this attempt's staging area. */ }
                throw;
            }
        }

        // A framework-dependent executable copied over a self-contained folder can fail
        // inside the native host, before managed startup or our crash reporter runs.
        internal static bool HasMismatchedDesktopHost(string folder)
        {
            var index = Path.Combine(folder, "Luckstrap.payload");
            var exe = Path.Combine(folder, "Luckstrap.exe");
            if (!File.Exists(index) || !File.Exists(exe) || !File.Exists(Path.Combine(folder, "hostfxr.dll"))) return false;
            try
            {
                if (new FileInfo(index).Length > 1024 * 1024) return false;
                string? expected = null;
                bool runtime = false;
                foreach (var row in File.ReadLines(index))
                {
                    if (row.Length < 67 || row.Substring(64, 2) != "  " || !row[..64].All(Uri.IsHexDigit)) continue;
                    if (row[66..].Equals("Luckstrap.exe", StringComparison.OrdinalIgnoreCase)) expected = row[..64];
                    if (row[66..].Equals("hostfxr.dll", StringComparison.OrdinalIgnoreCase)) runtime = true;
                }
                return runtime && expected is not null && !Integrations.UpdateService.VerifyChecksum(exe, expected);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        internal static bool PayloadMatches(string source, string destination)
        {
            try { return GetPayload(source).All(f => File.Exists(Path.Combine(destination, f)) && SameContent(Path.Combine(source, f), Path.Combine(destination, f))); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static IEnumerable<string> GetPayload(string dir)
        {
            const string manifest = "Luckstrap.payload";
            string index = Path.Combine(dir, manifest);
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(index))
            {
                foreach (var row in File.ReadLines(index))
                {
                    if (row.Length < 67 || row.Substring(64,2) != "  ") throw new IOException("Invalid package manifest");
                    string name = row[66..].Replace('/', Path.DirectorySeparatorChar);
                    string file = Path.Combine(dir, name);
                    if (!Allowed(name) || !files.Add(name) || !File.Exists(file) ||
                        !String.Equals(Integrations.UpdateService.ComputeSha256(file), row[..64], StringComparison.OrdinalIgnoreCase))
                        throw new IOException($"Invalid or missing component: {name}");
                }
                files.Add(manifest);
            }
            else
            {
                // Legacy folder builds do not have a manifest. Never copy settings, user data or logs.
                if (App.Variant == "full-folder") throw new IOException("Missing Luckstrap.payload");
                foreach (string file in Directory.EnumerateFiles(dir,"*",new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, AttributesToSkip = FileAttributes.ReparsePoint }))
                {
                    string relative = Path.GetRelativePath(dir, file);
                    if (Allowed(relative)) files.Add(relative);
                }
            }
            foreach (string name in new[] { "Luckstrap.exe", "Luckstrap.dll", "Luckstrap.runtimeconfig.json", "Luckstrap.deps.json", "System.Security.Cryptography.ProtectedData.dll" })
                if (!files.Contains(name)) throw new IOException($"Missing component: {name}");
            if (App.Variant == "full-folder")
                foreach (string name in new[] { "coreclr.dll", "hostpolicy.dll", "hostfxr.dll", "PresentationNative_cor3.dll", "wpfgfx_cor3.dll" })
                    if (!files.Contains(name)) throw new IOException($"Missing runtime: {name}");
            return files;
        }

        private static bool Allowed(string relative)
        {
            if (Path.IsPathRooted(relative) || relative.Contains(':') || relative.Split(Path.DirectorySeparatorChar).Any(s => s == ".." || s == "." || s.Length == 0 || s.EndsWith('.') || s.EndsWith(' '))) return false;
            string file = Path.GetFileName(relative);
            if (file != relative) return relative.Split(Path.DirectorySeparatorChar).Length == 2 && file.EndsWith(".resources.dll",StringComparison.OrdinalIgnoreCase);
            return file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) ||
                (file.StartsWith("License", StringComparison.OrdinalIgnoreCase) && file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) ||
                file is "Luckstrap.exe" or "Luckstrap.deps.json" or "Luckstrap.runtimeconfig.json" or "createdump.exe" or "ThirdPartyNotices.txt" or "THIRD-PARTY-NOTICES.TXT" or "THIRD-PARTY-NOTICES.txt";
        }
    }
}
