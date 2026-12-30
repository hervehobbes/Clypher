using System.Text.RegularExpressions;

namespace Clypher.Helpers;

/// <summary>Regular expression settings of the "/r" search, shared by the SQL regexp
/// function and the pattern validation of the search box.</summary>
public static class SearchRegex
{
    /// <summary>Engine options of every "/r" search.</summary>
    public const RegexOptions Options =
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Match timeout of every "/r" search. The non-backtracking engine runs in
    /// linear time, so it is a safety net required by the house rule, never reached in practice.</summary>
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    /// <summary>True when <paramref name="pattern"/> compiles with <see cref="Options"/>:
    /// false for a syntax error or a construct the non-backtracking engine rejects.</summary>
    public static bool IsValid(string pattern)
    {
        try
        {
            _ = new Regex(pattern, Options, MatchTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}
