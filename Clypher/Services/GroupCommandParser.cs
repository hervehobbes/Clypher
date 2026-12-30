using Clypher.Models;

namespace Clypher.Services;

/// <summary>Logique pure de la commande de recherche « /g &lt;groupe&gt; [texte] » :
/// résolution du groupe tapé et suggestions de noms.</summary>
public static class GroupCommandParser
{
    /// <summary>Groupe désigné par le début de <paramref name="rest"/> (texte saisi après
    /// « /g ») et texte restant à chercher ; groupe null si aucun ne correspond.</summary>
    public static (ClipGroup? Group, string Text) Parse(string rest, IEnumerable<ClipGroup> groups)
    {
        var input = rest.TrimStart();
        if (input.Length == 0) return (null, string.Empty);

        var ordered = groups.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

        var exact = ordered
            .Where(g => g.Name.Length > 0
                && input.StartsWith(g.Name, StringComparison.OrdinalIgnoreCase)
                && (input.Length == g.Name.Length || input[g.Name.Length] == ' '))
            .MaxBy(g => g.Name.Length);
        if (exact is not null) return (exact, input[exact.Name.Length..].Trim());

        var spaceIndex = input.IndexOf(' ');
        var firstWord = spaceIndex < 0 ? input : input[..spaceIndex];
        var remainder = spaceIndex < 0 ? string.Empty : input[spaceIndex..].Trim();
        var byPrefix = ordered.FirstOrDefault(g => g.Name.StartsWith(firstWord, StringComparison.OrdinalIgnoreCase));
        return byPrefix is not null ? (byPrefix, remainder) : (null, input.Trim());
    }

    /// <summary>Noms des groupes qui commencent par <paramref name="rest"/> (casse ignorée),
    /// par ordre alphabétique, <paramref name="max"/> au plus.</summary>
    public static IReadOnlyList<string> Suggest(string rest, IEnumerable<ClipGroup> groups, int max) =>
        groups
            .Where(g => g.Name.StartsWith(rest.TrimStart(), StringComparison.OrdinalIgnoreCase))
            .Select(g => g.Name)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
}
