using System;
using System.Globalization;

namespace UmiAchievementClaimer
{
    // Keep identifiers literal. For titles and descriptions, "dau tien" also finds "đầu tiên".
    internal static class SearchText
    {
        internal static bool Matches(string text, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            if (string.IsNullOrEmpty(text)) return false;
            if (text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                text.Replace('đ', 'd').Replace('Đ', 'D'),
                query.Replace('đ', 'd').Replace('Đ', 'D'),
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        }
    }
}
