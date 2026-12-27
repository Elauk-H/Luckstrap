using System.IO.Compression;

namespace Bloxstrap.Integrations
{
    /// <summary>
    /// 一键导出诊断包：把近期日志、崩溃报告、系统信息打包成 zip 方便贴到 GitHub Issue 或群聊。
    ///
    /// 和旧「导出数据」最大的区别：所有文本在写入 zip 前都逐行过一遍
    /// <see cref="CrashReporter.Redact(string)"/>，配置文件也不打包（里面有本地路径以外的偏好和账号关联），
    /// 账号密码/Cookie 不会因为发个诊断包就泄露出去。
    /// </summary>
    public static class DiagnosticBundle
    {
        public const int MaxLogFiles = 3;
        public const int MaxLogLinesPerFile = 800;
        public const int MaxCrashReports = 5;

        /// <summary>日志文件安全名：只保留文件名，去掉任何路径成分和非法字符。</summary>
        public static string SafeFileName(string? path)
        {
            if (String.IsNullOrWhiteSpace(path))
                return "unknown.log";

            string name = Path.GetFileName(path);

            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            return String.IsNullOrWhiteSpace(name) ? "unknown.log" : name;
        }

        /// <summary>取文本尾部最多 maxLines 行，逐行脱敏。</summary>
        public static string TailRedactedLines(string? text, int maxLines)
        {
            if (String.IsNullOrEmpty(text))
                return "";

            string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                                 .Split('\n');
            int start = Math.Max(0, lines.Length - Math.Max(1, maxLines));
            var selected = new List<string>();
            for (int i = start; i < lines.Length; i++)
                selected.Add(CrashReporter.Redact(lines[i]));

            return String.Join(Environment.NewLine, selected);
        }

        public static string BuildSystemInfo(string version, string variant, string osVersion, string runtimeVersion)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Version: {version} ({variant})");
            sb.AppendLine($"OS: {osVersion}");
            sb.AppendLine($"Runtime: {runtimeVersion}");
            sb.AppendLine($"MachineArchitecture: {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
            sb.AppendLine($"Culture: {System.Globalization.CultureInfo.CurrentUICulture.Name}");
            sb.AppendLine($"GeneratedUtc: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");
            return CrashReporter.Redact(sb.ToString());
        }

        /// <summary>
        /// 把收集好的内容写进目标 zip 流。字符串字典是虚拟名 → 文件内容（便于测试），
        /// 日志文件列表是磁盘路径（这里统一只读，不删除原文件）。
        /// </summary>
        public static void WriteTo(
            Stream destination,
            string systemInfo,
            IEnumerable<KeyValuePair<string, string>> logs,
            IEnumerable<KeyValuePair<string, string>> crashReports)
        {
            using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);

            var info = archive.CreateEntry("system-info.txt");
            using (var writer = new StreamWriter(info.Open(), Encoding.UTF8))
                writer.Write(systemInfo);

            var readme = archive.CreateEntry("README.txt");
            using (var writer = new StreamWriter(readme.Open(), Encoding.UTF8))
            {
                writer.WriteLine("Luckstrap diagnostic bundle");
                writer.WriteLine("Contains: system-info.txt, Logs/ (most recent logs, credentials redacted), Crashes/ (crash reports, credentials redacted).");
                writer.WriteLine("Review these files before sharing them online. Send the zip in a GitHub issue or support chat.");
            }

            foreach (var kv in logs)
            {
                string name = SafeFileName(kv.Key);
                var entry = archive.CreateEntry($"Logs/{name}");
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(TailRedactedLines(kv.Value, MaxLogLinesPerFile));
            }

            foreach (var kv in crashReports)
            {
                string name = SafeFileName(kv.Key);
                var entry = archive.CreateEntry($"Crashes/{name}");
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(CrashReporter.Redact(kv.Value));
            }
        }

        /// <summary>从磁盘收集文件（安全读取被占用的日志，用 FileShare.ReadWrite）并生成 zip。</summary>
        public static string CreateZipOnDisk(
            string outputPath,
            string version,
            string variant,
            string? logsDirectory = null,
            string? crashDirectory = null)
        {
            logsDirectory ??= Paths.Initialized ? Paths.Logs : Path.Combine(Paths.LocalAppData, App.ProjectName, "Logs");
            crashDirectory ??= CrashReporter.GetReportDirectory();

            string systemInfo = BuildSystemInfo(version, variant, Environment.OSVersion.ToString(), Environment.Version.ToString());

            var logs = new List<KeyValuePair<string, string>>();
            if (Directory.Exists(logsDirectory))
            {
                var allLogs = new DirectoryInfo(logsDirectory).GetFiles("*.log");
                string? activeLog = App.Logger.FileLocation;

                var logFiles = allLogs
                    .OrderByDescending(f => activeLog is not null && String.Equals(f.FullName, activeLog, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenByDescending(f => f.LastWriteTimeUtc)
                    .Take(MaxLogFiles)
                    .ToList();

                foreach (FileInfo file in logFiles)
                    logs.Add(new KeyValuePair<string, string>(file.Name, SafeReadTail(file.FullName, MaxLogLinesPerFile)));
            }

            var crashes = new List<KeyValuePair<string, string>>();
            if (Directory.Exists(crashDirectory))
            {
                var crashFiles = new DirectoryInfo(crashDirectory)
                    .GetFiles("crash-*.txt")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(MaxCrashReports);

                foreach (FileInfo file in crashFiles)
                    crashes.Add(new KeyValuePair<string, string>(file.Name, SafeReadAll(file.FullName)));
            }

            string dir = Path.GetDirectoryName(outputPath) ?? ".";
            Directory.CreateDirectory(dir);

            using var fileStream = File.Create(outputPath);
            WriteTo(fileStream, systemInfo, logs, crashes);

            return outputPath;
        }

        private static string SafeReadTail(string path, int maxLines)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                string all = reader.ReadToEnd();
                return TailRedactedLines(all, maxLines);
            }
            catch (Exception ex)
            {
                return $"[could not read log: {CrashReporter.Redact(ex.Message)}]";
            }
        }

        private static string SafeReadAll(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return reader.ReadToEnd();
            }
            catch (Exception ex)
            {
                return $"[could not read report: {CrashReporter.Redact(ex.Message)}]";
            }
        }
    }
}
