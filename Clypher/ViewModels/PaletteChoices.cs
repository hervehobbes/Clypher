using System.Globalization;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Un choix du second niveau de la palette de commandes (un thème, par exemple).</summary>
/// <param name="Id">Valeur rendue à la fenêtre quand le choix est retenu.</param>
/// <param name="Title">Libellé affiché.</param>
/// <param name="NeutralTitle">Libellé anglais, cherché en plus du libellé affiché.</param>
/// <param name="IsCurrent">Vrai pour la valeur en vigueur.</param>
public sealed record PaletteChoice(string Id, string Title, string NeutralTitle, bool IsCurrent);

/// <summary>Listes de choix du second niveau de la palette de commandes.</summary>
public static class PaletteChoices
{
    /// <summary>Id of the "New workspace…" choice; not a number, so never a workspace id.</summary>
    public const string NewWorkspaceChoiceId = "new";

    /// <summary>« Suivre le système » puis les thèmes, dans l'ordre du sélecteur des
    /// Paramètres. Une préférence inconnue fait de « Suivre le système » la valeur en
    /// vigueur, comme dans les Paramètres.</summary>
    public static IReadOnlyList<PaletteChoice> Themes(string currentPreference, CultureInfo? uiCulture)
    {
        var current = ThemePalette.EstUneOption(currentPreference) ? currentPreference : "System";
        return
        [
            new("System",
                Strings.ResourceManager.GetString(nameof(Strings.Settings_Theme_FollowSystem), uiCulture)!,
                Strings.ResourceManager.GetString(nameof(Strings.Settings_Theme_FollowSystem), CultureInfo.InvariantCulture)!,
                current == "System"),
            .. ThemePalette.Themes.Select(t => new PaletteChoice(t.Id, t.Libelle, t.Libelle, current == t.Id)),
        ];
    }

    /// <summary>Les groupes, dans l'ordre donné ; celui que partage la sélection
    /// (<paramref name="currentGroupId"/>, null : aucun) est la valeur en vigueur. Les
    /// noms de groupes sont des données : ni traduits, ni doublés en anglais.</summary>
    public static IReadOnlyList<PaletteChoice> Groups(IEnumerable<ClipGroup> groups, int? currentGroupId) =>
        groups
            .Select(g => new PaletteChoice(g.Id.ToString(CultureInfo.InvariantCulture), g.Name, g.Name, g.Id == currentGroupId))
            .ToList();

    /// <summary>Les workspaces actifs dans l'ordre du repository (le défaut en tête) ;
    /// celui d'<paramref name="activeId"/> est la valeur en vigueur. Le libellé du défaut
    /// vient des ressources, les autres noms sont des données.</summary>
    public static IReadOnlyList<PaletteChoice> Workspaces(IEnumerable<Workspace> workspaces, int activeId, CultureInfo? uiCulture) =>
        workspaces
            .Select(ws => new PaletteChoice(
                ws.Id.ToString(CultureInfo.InvariantCulture),
                WorkspaceService.DisplayName(ws, uiCulture),
                WorkspaceService.DisplayName(ws, CultureInfo.InvariantCulture),
                ws.Id == activeId))
            .ToList();

    /// <summary>Choices of "Switch workspace…": <see cref="Workspaces"/>, then "New workspace…"
    /// (<see cref="NewWorkspaceChoiceId"/>), which is never the current value.</summary>
    public static IReadOnlyList<PaletteChoice> SwitchWorkspace(IEnumerable<Workspace> workspaces, int activeId, CultureInfo? uiCulture) =>
    [
        .. Workspaces(workspaces, activeId, uiCulture),
        new(NewWorkspaceChoiceId,
            Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Choice_NewWorkspace), uiCulture)!,
            Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Choice_NewWorkspace), CultureInfo.InvariantCulture)!,
            false),
    ];

    /// <summary>Les deux modes de la recherche par tags, ET puis OU, avec les libellés
    /// du sélecteur de l'onglet Tags. Le mode en vigueur est lu comme la recherche le lit
    /// (casse ignorée, ET si la valeur est illisible).</summary>
    public static IReadOnlyList<PaletteChoice> TagSearchModes(string currentMode, CultureInfo? uiCulture)
    {
        var current = Enum.TryParse<TagMatchMode>(currentMode, ignoreCase: true, out var mode) ? mode : TagMatchMode.And;
        return
        [
            Choice(TagMatchMode.And, nameof(Strings.TagsManagement_ComboItem_TagModeAnd)),
            Choice(TagMatchMode.Or, nameof(Strings.TagsManagement_ComboItem_TagModeOr)),
        ];

        PaletteChoice Choice(TagMatchMode value, string key) => new(value.ToString(),
            Strings.ResourceManager.GetString(key, uiCulture)!,
            Strings.ResourceManager.GetString(key, CultureInfo.InvariantCulture)!,
            value == current);
    }
}
