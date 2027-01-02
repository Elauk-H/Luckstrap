using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Luckstrap.LiteBootstrapper;

internal static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private const uint MB_OK = 0x0;
    private const uint MB_YESNO = 0x4;
    private const uint MB_ICONQUESTION = 0x20;
    private const uint MB_ICONWARNING = 0x30;
    private const uint MB_ICONERROR = 0x10;
    private const int IDYES = 6;

    private const string RuntimeInstallerUrlPrimary = "https://luckstrap.elauk.top/dl/runtime/dotnet-10-desktop-runtime-win-x64.exe";
    private const string RuntimeInstallerUrlFallback = "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe";
    private const string RuntimeManualPage = "https://dotnet.microsoft.com/download/dotnet/10.0";

    [STAThread]
    private static int Main(string[] args)
    {
        // CI smoke-test switch: never show UI or launch payload, just report runtime presence
        if (args.Contains("--check-runtime"))
            return HasDesktopRuntime10() ? 0 : 2;

        if (!HasDesktopRuntime10())
        {
            if (!EnsureRuntimeInstalled())
                return 1;
        }

        try
        {
            string payloadPath = ExtractPayload();
            LaunchPayload(payloadPath, args);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBoxW(IntPtr.Zero, "无法启动 Luckstrap Lite。请完整解压自带运行库的桌面版 Luckstrap-Desktop-win-x64.zip。\n\n" + ex.Message, "Luckstrap", MB_OK | MB_ICONERROR);
            return 1;
        }
    }

    internal static bool HasDesktopRuntime10()
    {
        return FindRuntime() is not null;
    }

    private static string? FindRuntime()
    {
        string? registered = null;
        try
        {
            using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32);
            using var key = hive.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
            registered = key?.GetValue("InstallLocation") as string;
        }
        catch (Exception) { /* A restricted registry does not rule out a local runtime. */ }
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var root in new[] { Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"),
            Environment.GetEnvironmentVariable("DOTNET_ROOT"), registered, Path.Combine(pf, "dotnet") })
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            try
            {
                var hosts = Path.Combine(root, "host", "fxr");
                var shared = Path.Combine(root, "shared");
                var framework = Path.Combine(shared, "Microsoft.NETCore.App");
                var desktop = Path.Combine(shared, "Microsoft.WindowsDesktop.App");
                if (!Directory.Exists(hosts) || !Directory.Exists(framework) || !Directory.Exists(desktop)) continue;
                if (!Directory.EnumerateDirectories(hosts).Any(d => Version.TryParse(Path.GetFileName(d), out var v) && v.Major >= 10 && IsX64(Path.Combine(d, "hostfxr.dll")))) continue;
                var core = Directory.EnumerateDirectories(framework).Where(d => IsX64(Path.Combine(d, "coreclr.dll")))
                    .Select(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : null)
                    .Where(v => v is { Major: 10, Minor: 0 }).Max();
                if (core is null) continue;
                if (Directory.EnumerateDirectories(desktop).Any(d => Version.TryParse(Path.GetFileName(d), out var v) &&
                    v.Major == 10 && v.Minor == 0 && v <= core && File.Exists(Path.Combine(d, "PresentationFramework.dll")) &&
                    IsX64(Path.Combine(d, "wpfgfx_cor3.dll")))) return root;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }

    private static bool IsX64(string file)
    {
        if (!File.Exists(file)) return false;
        using var reader = new BinaryReader(File.OpenRead(file));
        if (reader.BaseStream.Length < 64 || reader.ReadUInt16() != 0x5A4D) return false;
        reader.BaseStream.Position = 60;
        int offset = reader.ReadInt32();
        if (offset < 64 || offset > reader.BaseStream.Length - 6) return false;
        reader.BaseStream.Position = offset;
        return reader.ReadUInt32() == 0x4550 && reader.ReadUInt16() == 0x8664;
    }

    private static bool EnsureRuntimeInstalled()
    {
        string zh = "运行 Luckstrap Lite 版需要微软 .NET 10 桌面运行时（只装一次，约 57 MB）。\n\n点击「是」自动下载并安装（下载失败会自动切换备用源），安装完成后将自动打开 Luckstrap。";
        int choice = MessageBoxW(IntPtr.Zero, zh, "Luckstrap 需要安装 .NET 10 运行时", MB_YESNO | MB_ICONQUESTION);
        if (choice != IDYES)
            return false;

        string dest = Path.Combine(Path.GetTempPath(), "dotnet-10-desktop-runtime-win-x64.exe");

        foreach (string url in new[] { RuntimeInstallerUrlPrimary, RuntimeInstallerUrlFallback })
        {
            try
            {
                if (File.Exists(dest))
                    File.Delete(dest);

                string curl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
                if (!File.Exists(curl)) curl = "curl.exe";

                var psi = new ProcessStartInfo
                {
                    FileName = curl,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                psi.ArgumentList.Add("-fsSL");
                psi.ArgumentList.Add("--retry");
                psi.ArgumentList.Add("2");
                psi.ArgumentList.Add("--connect-timeout");
                psi.ArgumentList.Add("15");
                psi.ArgumentList.Add("--max-time");
                psi.ArgumentList.Add("600");
                psi.ArgumentList.Add("-o");
                psi.ArgumentList.Add(dest);
                psi.ArgumentList.Add(url);

                using var proc = Process.Start(psi);
                if (proc is null) continue;
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEndAsync();
                proc.WaitForExit();
                Task.WaitAll(stdout, stderr);

                if (proc.ExitCode == 0 && File.Exists(dest) && new FileInfo(dest).Length > 10 * 1024 * 1024)
                    break;
            }
            catch { }
        }

        if (!File.Exists(dest) || new FileInfo(dest).Length <= 10 * 1024 * 1024)
            return OfferManualInstall("自动下载运行时失败（网络连接超时或被拦截）。");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = dest,
                Arguments = "/passive /norestart",
                UseShellExecute = true
            };
            using var proc = Process.Start(psi);
            if (proc is null)
                return OfferManualInstall("无法启动运行时安装程序。");

            proc.WaitForExit();
            if ((proc.ExitCode == 0 || proc.ExitCode == 3010) && HasDesktopRuntime10())
                return true;

            return OfferManualInstall("运行时安装未完成（退出码 " + proc.ExitCode + "），或安装后仍未检测到 .NET 10 桌面运行时。");
        }
        catch (Exception ex)
        {
            return OfferManualInstall("安装运行时时出错：" + ex.Message);
        }
    }

    private static bool OfferManualInstall(string reason)
    {
        int choice = MessageBoxW(IntPtr.Zero,
            reason + "\n\n是否打开微软官方 .NET 10 下载页面，手动下载安装「Windows x64 桌面运行时」？",
            "Luckstrap 安装提示", MB_YESNO | MB_ICONWARNING);

        if (choice == IDYES)
        {
            try
            {
                Process.Start(new ProcessStartInfo(RuntimeManualPage) { UseShellExecute = true });
            }
            catch { }
        }
        return false;
    }

    private static string ExtractPayload()
    {
        var asm = Assembly.GetExecutingAssembly();
        string? resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(".gz", StringComparison.OrdinalIgnoreCase));
        if (resName is null)
            throw new InvalidOperationException("Embedded payload resource is missing from this build.");

        string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Luckstrap", "RuntimeBootstrap");
        Directory.CreateDirectory(baseDir);

        using (var input = asm.GetManifestResourceStream(resName)!)
        using (var ms = new MemoryStream())
        {
            input.CopyTo(ms);
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ms.ToArray())).Substring(0, 16).ToLowerInvariant();
            string finalPath = Path.Combine(baseDir, $"Luckstrap-{hash}.exe");

            // The cache may contain a truncated previous extraction. Never launch it unchecked.
            ms.Position = 0;
            using var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress);
            using var payload = new MemoryStream();
            gz.CopyTo(payload);
            var expected = System.Security.Cryptography.SHA256.HashData(payload.GetBuffer().AsSpan(0, (int)payload.Length));
            bool Matches()
            {
                if (!File.Exists(finalPath)) return false;
                using var stream = File.OpenRead(finalPath);
                return stream.Length == payload.Length && System.Security.Cryptography.SHA256.HashData(stream).AsSpan().SequenceEqual(expected);
            }
            if (!Matches())
            {
                string tmpPath = finalPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var fs = File.Open(tmpPath, FileMode.CreateNew, FileAccess.Write)) payload.WriteTo(fs);
                    try { File.Move(tmpPath, finalPath, true); }
                    catch (IOException) when (Matches()) { }
                    if (!Matches()) throw new IOException("Invalid Lite payload");
                }
                finally { try { File.Delete(tmpPath); } catch (IOException) { } }
            }

            return finalPath;
        }
    }

    private static void LaunchPayload(string exePath, string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exePath)
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        psi.Environment["DOTNET_ROOT_X64"] = FindRuntime() ?? throw new InvalidOperationException("Missing x64 Windows Desktop Runtime 10.0");
        using var child = Process.Start(psi) ?? throw new InvalidOperationException("The desktop process could not start.");
        if (child.WaitForExit(1600) && child.ExitCode != 0)
            throw new InvalidOperationException($"Lite exited during startup (0x{child.ExitCode:X8}).");
    }
}
