namespace Bloxstrap
{
    /// <summary>
    /// 账号备注的纯逻辑：备注只用来展示，绝不写回 Roblox 的用户名 / cookie 文件。
    /// 这样改名不会把切换账号时的登录名搞乱。
    /// </summary>
    public static class AccountNotes
    {
        public const int MaxLength = 40;

        /// <summary>去掉首尾空白和换行，超长截断。返回 null 表示没填备注。</summary>
        public static string? Normalize(string? raw)
        {
            if (String.IsNullOrWhiteSpace(raw))
                return null;

            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (char c in raw.Trim())
                sb.Append(c is '\r' or '\n' or '\t' ? ' ' : c);

            string result = String.Join(" ", sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (result.Length == 0)
                return null;

            return result.Length > MaxLength ? result.Substring(0, MaxLength) : result;
        }

        /// <summary>列表显示标题：备注优先，其次是显示名，最后是用户名。</summary>
        public static string DisplayTitle(string? note, string? displayName, string? name)
        {
            string? n = Normalize(note);
            if (!String.IsNullOrWhiteSpace(n))
                return n;

            if (!String.IsNullOrWhiteSpace(displayName))
                return displayName!;

            if (!String.IsNullOrWhiteSpace(name))
                return name!;

            return "Account";
        }

        /// <summary>副标题：始终保留真实 @用户名 / ID / 保存时间，备注改了也找得到这是哪个号。</summary>
        public static string BuildSubtitle(string? name, long userId, string prefixSavedAt, string savedAtText)
        {
            var parts = new List<string>();

            if (!String.IsNullOrWhiteSpace(name))
                parts.Add("@" + name);

            if (userId > 0)
                parts.Add("ID " + userId.ToString(CultureInfo.InvariantCulture));

            parts.Add(prefixSavedAt + savedAtText);
            return String.Join(" · ", parts);
        }
    }
}
