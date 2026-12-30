using System.Text.RegularExpressions;
using Clypher.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Data;

public static class SqliteFunctions
{
    /// <summary>Registers regexp(pattern, input), which backs the SQL REGEXP operator.
    /// A NULL input never matches.</summary>
    public static void Register(SqliteConnection connection)
    {
        connection.CreateFunction(
            "regexp",
            (string pattern, string? input) => input is not null && Regex.IsMatch(input, pattern, SearchRegex.Options, SearchRegex.MatchTimeout),
            isDeterministic: true);
    }
}
