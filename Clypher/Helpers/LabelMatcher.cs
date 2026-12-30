using System.Globalization;

namespace Clypher.Helpers;

public static class LabelMatcher
{
    public static bool Matches(string label, string query, CultureInfo culture)
    {
        if (string.IsNullOrEmpty(query)) return true;
        if (string.IsNullOrEmpty(label)) return false;
        return culture.CompareInfo.IndexOf(label, query,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    public static bool MatchesAllWords(string query, CultureInfo culture, string label, string alternateLabel)
    {
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => StartsAnyWord(label, word, culture) || StartsAnyWord(alternateLabel, word, culture));
    }

    private static bool StartsAnyWord(string label, string prefix, CultureInfo culture)
    {
        for (var i = 0; i < label.Length; i++)
        {
            var startsWord = char.IsLetterOrDigit(label[i]) && (i == 0 || !char.IsLetterOrDigit(label[i - 1]));
            if (startsWord && culture.CompareInfo.IsPrefix(label.AsSpan(i), prefix,
                    CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace))
            {
                return true;
            }
        }
        return false;
    }
}
