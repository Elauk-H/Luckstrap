namespace Bloxstrap.Utility
{
    /// <summary>
    /// 设置搜索纯逻辑：关键词匹配、命中位置（页内高亮要用的目标文字）、归一化比较。
    /// 和 WPF 控件解耦，单元测试直接跑。
    /// </summary>
    public static class SettingSearch
    {
        /// <summary>大小写不敏感的包含匹配，忽略前后空白。</summary>
        public static bool Matches(string? text, string? query)
        {
            if (String.IsNullOrWhiteSpace(text) || String.IsNullOrWhiteSpace(query))
                return false;

            return text.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>目标标题是否就是要高亮的卡片标题（支持去空格、忽略中英文括号差异的模糊包含）。</summary>
        public static bool HeaderMatches(string? cardHeader, string? targetText)
        {
            if (String.IsNullOrWhiteSpace(cardHeader) || String.IsNullOrWhiteSpace(targetText))
                return false;

            string a = Normalize(cardHeader);
            string b = Normalize(targetText);

            if (a.Length == 0 || b.Length == 0)
                return false;

            return a == b || a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal);
        }

        public static string Normalize(string text)
        {
            var sb = new StringBuilder(text.Length);

            foreach (char c in text)
            {
                if (Char.IsWhiteSpace(c) || c is '(' or ')' or '（' or '）' or ':' or '：')
                    continue;

                sb.Append(Char.ToLowerInvariant(c));
            }

            return sb.ToString();
        }

        /// <summary>
        /// 计算目标文字在候选集合里的最佳匹配索引：完全相等优先，其次前缀，再其次包含。
        /// 都没命中返回 -1。
        /// </summary>
        public static int BestMatchIndex(IReadOnlyList<string?> candidates, string? target)
        {
            if (candidates is null || String.IsNullOrWhiteSpace(target))
                return -1;

            string t = Normalize(target);
            int contains = -1;

            for (int i = 0; i < candidates.Count; i++)
            {
                string n = Normalize(candidates[i] ?? "");
                if (n.Length == 0)
                    continue;

                if (n == t)
                    return i;

                if (contains < 0 && n.Contains(t, StringComparison.Ordinal))
                    contains = i;
            }

            return contains;
        }
    }
}
