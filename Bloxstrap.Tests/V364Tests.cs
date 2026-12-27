using System.Text.Json;
using System.IO.Compression;

using Bloxstrap.Integrations;
using Bloxstrap.Resources;
using Bloxstrap.Utility;

using Xunit;

namespace Bloxstrap.Tests
{
    public class V364Tests
    {
        // ── 搜索匹配与高亮定位 ──────────────────────────────────────────

        [Fact]
        public void SettingSearch_MatchesCaseInsensitiveAndTrims()
        {
            Assert.True(SettingSearch.Matches("Check for updates", "check"));
            Assert.True(SettingSearch.Matches("  检查更新 ", "更新"));
            Assert.False(SettingSearch.Matches("Check for updates", ""));
            Assert.False(SettingSearch.Matches(null, "a"));
        }

        [Fact]
        public void SettingSearch_HeaderMatchesIgnoresSpacesBracketsAndCase()
        {
            Assert.True(SettingSearch.HeaderMatches("Frame rate limit (FPS)", "framerate limit"));
            Assert.True(SettingSearch.HeaderMatches("帧率上限（FPS）", "帧率上限"));
            Assert.False(SettingSearch.HeaderMatches("主题", "抗锯齿"));
        }

        [Fact]
        public void SettingSearch_BestMatchIndexPrefersExactOverPartial()
        {
            var items = new string?[] { "Check for updates now", "Check for updates", null, "Save crash reports" };
            Assert.Equal(1, SettingSearch.BestMatchIndex(items, "Check for updates"));
            Assert.Equal(3, SettingSearch.BestMatchIndex(items, "crash"));
            Assert.Equal(-1, SettingSearch.BestMatchIndex(items, "不存在的东西"));
        }

        [Fact]
        public void NewBundleAndNoteResourceKeys_ExistInEnglishAndChinese()
        {
            Assert.False(String.IsNullOrWhiteSpace(Resources.Strings.Accounts_ExportBundleTitle));
            Assert.False(String.IsNullOrWhiteSpace(Resources.Strings.Accounts_ExportBundleDescription));
            Assert.False(String.IsNullOrWhiteSpace(Resources.Strings.Accounts_ExportBundleButton));
            Assert.False(String.IsNullOrWhiteSpace(Resources.Strings.Accounts_Note_Label));
            Assert.False(String.IsNullOrWhiteSpace(Resources.Strings.Accounts_SaveNote));
            Assert.False(String.IsNullOrWhiteSpace(Resources.Strings.Accounts_NoteHelp));
        }

        // ── 账号备注（不污染真实登录名） ─────────────────────────────────

        [Fact]
        public void AccountNotes_NormalizeStripsWhitespaceAndNewlines()
        {
            Assert.Null(AccountNotes.Normalize("   "));
            Assert.Null(AccountNotes.Normalize("\r\n"));
            Assert.Equal("大号 搬砖", AccountNotes.Normalize("  大号\r\n搬砖  "));
        }

        [Fact]
        public void AccountNotes_NormalizeTruncatesToMaxLength()
        {
            string longNote = new string('a', AccountNotes.MaxLength + 10);
            Assert.Equal(AccountNotes.MaxLength, AccountNotes.Normalize(longNote)!.Length);
        }

        [Fact]
        public void AccountNotes_DisplayTitlePrefersNoteWithoutLosingRealName()
        {
            var account = new SavedAccount
            {
                Name = "RealLoginName",
                DisplayName = "DisplayName",
                UserId = 12345,
                Note = "小号"
            };

            Assert.Equal("小号", AccountNotes.DisplayTitle(account.Note, account.DisplayName, account.Name));
            Assert.Equal("RealLoginName", account.Name); // 备注不能改真实登录名
            Assert.Equal("DisplayName", AccountNotes.DisplayTitle("", account.DisplayName, account.Name));
            Assert.Equal("RealLoginName", AccountNotes.DisplayTitle(null, "", account.Name));

            string sub = AccountNotes.BuildSubtitle(account.Name, account.UserId, "Saved: ", "12-26 20:00");
            Assert.Contains("@RealLoginName", sub);
            Assert.Contains("12345", sub);
        }

        [Fact]
        public void SavedAccount_OldJsonWithoutNote_DeserializesWithEmptyNote()
        {
            string json = "{\"Name\":\"foo\",\"UserId\":7,\"DisplayName\":\"Foo\",\"CookieBlob\":\"abc\"}";
            var acc = JsonSerializer.Deserialize<SavedAccount>(json);
            Assert.NotNull(acc);
            Assert.Equal("", acc!.Note);
            Assert.Equal("foo", acc.Name);
        }

        // ── 诊断包脱敏与打包 ───────────────────────────────────────────

        [Fact]
        public void DiagnosticBundle_RedactsSecretsInLogsAndCrashReports()
        {
            string secretCookie = ".ROBLOSECURITY=abcdef1234567890; HttpOnly";
            var logs = new[]
            {
                new KeyValuePair<string, string>("app.log", $"line1\nCookie: {secretCookie}\nAuthorization: Bearer abcdef\n")
            };
            var crashes = new[]
            {
                new KeyValuePair<string, string>("../evil-path.txt", "password=supersecret123")
            };

            using var ms = new MemoryStream();
            DiagnosticBundle.WriteTo(ms, "Version: 3.6.4", logs, crashes);
            ms.Position = 0;

            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            string allText = "";
            var names = new List<string>();

            foreach (var entry in zip.Entries)
            {
                names.Add(entry.FullName);
                using var reader = new StreamReader(entry.Open());
                string content = reader.ReadToEnd();
                Assert.DoesNotContain("abcdef1234567890", content);
                Assert.DoesNotContain("supersecret123", content);
                if (entry.Name != "README.txt") Assert.Contains("<redacted>", content);
                allText += content;
            }

            Assert.Contains("system-info.txt", names);
            Assert.Contains("Logs/app.log", names);
            // Zip entry 名字不能带 ../ 目录穿越
            Assert.Contains("Crashes/evil-path.txt", names);
        }

        [Fact]
        public void DiagnosticBundle_TailRedactedLinesKeepsOnlyRequestedTail()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 100; i++)
                sb.AppendLine($"log-{i}");
            sb.Append("token=secret999");

            string tail = DiagnosticBundle.TailRedactedLines(sb.ToString(), 10);
            Assert.DoesNotContain("log-10\n", tail);
            Assert.Contains("log-99", tail);
            Assert.DoesNotContain("secret999", tail);
        }

        [Fact]
        public void DiagnosticBundle_SafeFileNameStripsPathTraversal()
        {
            Assert.Equal("evil.txt", DiagnosticBundle.SafeFileName("C:\\Users\\admin\\secret\\evil.txt"));
            Assert.Equal("evil.txt", DiagnosticBundle.SafeFileName("../../etc/evil.txt"));
        }
    }
}
