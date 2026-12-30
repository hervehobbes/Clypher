using System.Globalization;
using Clypher.Helpers;
using Clypher.Resources;

namespace Clypher.ViewModels;

/// <summary>Une ligne de la palette de commandes, déjà résolue.</summary>
public sealed class PaletteCommandItem
{
    /// <summary>Commande exécutée quand la ligne est choisie.</summary>
    public required PaletteCommandId Id { get; init; }

    /// <summary>« Catégorie : Libellé » dans la langue d'affichage.</summary>
    public required string Title { get; init; }

    /// <summary>Le même titre en anglais neutre, cherché en plus du titre affiché.</summary>
    public required string NeutralTitle { get; init; }

    /// <summary>Raccourci affiché à droite, chaîne vide si la commande n'en a pas.</summary>
    public required string Shortcut { get; init; }

    /// <summary>Vrai si un raccourci est à afficher.</summary>
    public bool HasShortcut => Shortcut.Length > 0;

    /// <summary>État d'une bascule (« Activé » / « Désactivé »), chaîne vide sinon.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>Vrai si la ligne est une bascule dont l'état est à afficher.</summary>
    public bool HasState => State.Length > 0;

    /// <summary>Valeur du choix pour une ligne du second niveau, null pour une commande.</summary>
    public string? ChoiceId { get; init; }
}

/// <summary>Palette de commandes (Ctrl+Shift+P) : liste des commandes disponibles,
/// filtrée mot à mot par la frappe sur le titre affiché et sur le titre anglais. Ne
/// connaît pas l'exécution : la fenêtre lit <see cref="CurrentCommand"/> et agit.</summary>
public sealed class CommandPaletteViewModel : BaseViewModel
{
    private readonly Func<PaletteCommandId, bool> _isAvailable;
    private readonly Func<PaletteCommandId, bool?>? _toggleState;
    private readonly Func<PaletteCommandId, IReadOnlyList<PaletteChoice>?>? _choices;
    private readonly Func<IReadOnlyList<PaletteCommandId>>? _recentCommands;
    private readonly CultureInfo? _uiCulture;
    private readonly IReadOnlyList<PaletteCommandItem> _allItems;
    private IReadOnlyList<PaletteCommandItem> _availableItems = [];
    private IReadOnlyList<PaletteCommandItem> _availableCommands = [];
    private PaletteCommandItem? _choosingFrom;
    private IReadOnlyList<PaletteCommandItem> _visibleItems = [];
    private string _query = string.Empty;
    private int _selectedIndex = -1;

    /// <summary>Construit les lignes de toutes les commandes du catalogue, titres
    /// résolus dans <paramref name="uiCulture"/> (null : culture d'interface courante).
    /// <paramref name="isAvailable"/> et <paramref name="toggleState"/> (null : la
    /// commande n'est pas une bascule) sont interrogés à chaque ouverture,
    /// <paramref name="choices"/> (null : la commande s'exécute directement) quand une
    /// commande est choisie, <paramref name="recentCommands"/> (null : aucune) à chaque
    /// ouverture.</summary>
    public CommandPaletteViewModel(Func<PaletteCommandId, bool> isAvailable, CultureInfo? uiCulture,
        Func<PaletteCommandId, bool?>? toggleState = null,
        Func<PaletteCommandId, IReadOnlyList<PaletteChoice>?>? choices = null,
        Func<IReadOnlyList<PaletteCommandId>>? recentCommands = null)
    {
        _isAvailable = isAvailable;
        _toggleState = toggleState;
        _choices = choices;
        _recentCommands = recentCommands;
        _uiCulture = uiCulture;
        _allItems = ShortcutCatalog.PaletteCommands.Select(c => BuildItem(c, uiCulture)).ToList();
    }

    /// <summary>La frappe courante, filtrant la liste.</summary>
    public string Query
    {
        get => _query;
        private set => SetProperty(ref _query, value);
    }

    /// <summary>Vrai si une frappe est en cours : l'overlay l'affiche à la place de l'invite.</summary>
    public bool HasQuery => Query.Length > 0;

    /// <summary>Vrai si la frappe est vide : l'overlay affiche l'invite.</summary>
    public bool HasNoQuery => Query.Length == 0;

    /// <summary>Vrai quand la palette présente les choix d'une commande (second niveau).</summary>
    public bool IsChoosing => _choosingFrom is not null;

    /// <summary>Titre de l'overlay : « Commandes », ou au second niveau le titre de la
    /// commande dont on choisit la valeur.</summary>
    public string Heading =>
        _choosingFrom?.Title ?? Resource(nameof(Strings.QuickSearch_CommandPalette_Title), _uiCulture);

    /// <summary>Invite affichée quand la frappe est vide.</summary>
    public string Hint => Resource(IsChoosing
        ? nameof(Strings.QuickSearch_CommandPalette_ChoiceHint)
        : nameof(Strings.QuickSearch_CommandPalette_TypeHint), _uiCulture);

    /// <summary>Commandes disponibles à l'ouverture et retenues par la frappe : les
    /// récentes en tête, puis l'ordre du catalogue.</summary>
    public IReadOnlyList<PaletteCommandItem> VisibleItems
    {
        get => _visibleItems;
        private set => SetProperty(ref _visibleItems, value);
    }

    /// <summary>Vrai si aucune commande ne correspond.</summary>
    public bool IsEmpty => VisibleItems.Count == 0;

    /// <summary>Index de la ligne courante dans <see cref="VisibleItems"/>, -1 si vide.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SetProperty(ref _selectedIndex, value);
    }

    /// <summary>Commande de la ligne courante, null si aucune.</summary>
    public PaletteCommandId? CurrentCommand =>
        SelectedIndex >= 0 && SelectedIndex < VisibleItems.Count ? VisibleItems[SelectedIndex].Id : null;

    /// <summary>Ligne courante, null si aucune.</summary>
    public PaletteCommandItem? CurrentItem =>
        SelectedIndex >= 0 && SelectedIndex < VisibleItems.Count ? VisibleItems[SelectedIndex] : null;

    /// <summary>Ouvre la palette au premier niveau : relit la disponibilité, l'état des
    /// bascules et les commandes récentes, vide la frappe et sélectionne la première
    /// ligne.</summary>
    public void Open()
    {
        _choosingFrom = null;
        var recent = _recentCommands?.Invoke() ?? [];
        _availableCommands = _allItems
            .Where(i => _isAvailable(i.Id))
            .OrderBy(i => RecentRank(recent, i.Id))
            .Select(WithState)
            .ToList();
        _availableItems = _availableCommands;
        Query = string.Empty;
        RebuildItems();
        NotifyLevel();
    }

    /// <summary>Caractère imprimable : s'ajoute à la frappe et refiltre.</summary>
    public void Type(string text)
    {
        Query += text;
        RebuildItems();
    }

    /// <summary>Retour arrière : retire le dernier caractère de la frappe et refiltre.
    /// Retourne faux si la frappe est déjà vide.</summary>
    public bool Erase()
    {
        if (Query.Length == 0) return false;
        Query = Query[..^1];
        RebuildItems();
        return true;
    }

    /// <summary>↑/↓ : déplace la sélection d'un cran, borné aux extrémités.</summary>
    public void MoveSelection(int delta)
    {
        if (VisibleItems.Count == 0) return;
        SelectedIndex = Math.Clamp(SelectedIndex + delta, 0, VisibleItems.Count - 1);
    }

    /// <summary>Ouvre la palette directement au second niveau de
    /// <paramref name="id"/>. Retourne faux, sans second niveau, si la commande est
    /// indisponible ou sans choix : l'appelant ne montre alors rien.</summary>
    public bool OpenChoices(PaletteCommandId id)
    {
        Open();
        if (_availableCommands.FirstOrDefault(c => c.Id == id) is not { } command) return false;
        return EnterChoices(command);
    }

    /// <summary>Entrée ou clic sur une commande à choix : présente ses choix, la valeur
    /// en vigueur sélectionnée. Retourne faux si la commande n'a pas de choix : elle
    /// s'exécute alors normalement.</summary>
    public bool EnterChoices(PaletteCommandItem command)
    {
        if (_choices?.Invoke(command.Id) is not { } choices) return false;

        _choosingFrom = command;
        _availableItems = choices.Select(c => new PaletteCommandItem
        {
            Id = command.Id,
            ChoiceId = c.Id,
            Title = c.Title,
            NeutralTitle = c.NeutralTitle,
            Shortcut = string.Empty,
            State = c.IsCurrent ? Resource(nameof(Strings.QuickSearch_CommandPalette_State_Current), _uiCulture) : string.Empty,
        }).ToList();
        Query = string.Empty;
        RebuildItems();
        var current = choices.ToList().FindIndex(c => c.IsCurrent);
        if (current >= 0) SelectedIndex = current;
        NotifyLevel();
        return true;
    }

    /// <summary>Échap, ou Retour arrière sur une frappe vide, au second niveau : revient
    /// aux commandes, la frappe vidée et la commande quittée sélectionnée. Retourne faux
    /// au premier niveau.</summary>
    public bool LeaveChoices()
    {
        if (_choosingFrom is not { } command) return false;

        _choosingFrom = null;
        _availableItems = _availableCommands;
        Query = string.Empty;
        RebuildItems();
        SelectedIndex = VisibleItems.ToList().IndexOf(command);
        NotifyLevel();
        return true;
    }

    private void RebuildItems()
    {
        VisibleItems = _availableItems
            .Where(i => LabelMatcher.MatchesAllWords(Query, AppCulture.Formatting, i.Title, i.NeutralTitle))
            .ToList();
        SelectedIndex = VisibleItems.Count > 0 ? 0 : -1;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CurrentCommand));
        OnPropertyChanged(nameof(HasQuery));
        OnPropertyChanged(nameof(HasNoQuery));
    }

    private void NotifyLevel()
    {
        OnPropertyChanged(nameof(IsChoosing));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(Hint));
    }

    // OrderBy est stable : à rang égal (int.MaxValue), les commandes non récentes
    // gardent l'ordre du catalogue.
    private static int RecentRank(IReadOnlyList<PaletteCommandId> recent, PaletteCommandId id)
    {
        for (var i = 0; i < recent.Count; i++)
        {
            if (recent[i] == id) return i;
        }
        return int.MaxValue;
    }

    private PaletteCommandItem WithState(PaletteCommandItem item)
    {
        if (_toggleState?.Invoke(item.Id) is not { } isOn) return item;
        var stateKey = isOn
            ? nameof(Strings.QuickSearch_CommandPalette_State_On)
            : nameof(Strings.QuickSearch_CommandPalette_State_Off);
        return new PaletteCommandItem
        {
            Id = item.Id,
            Title = item.Title,
            NeutralTitle = item.NeutralTitle,
            Shortcut = item.Shortcut,
            State = Resource(stateKey, _uiCulture),
        };
    }

    private static PaletteCommandItem BuildItem(PaletteCommand command, CultureInfo? uiCulture) => new()
    {
        Id = command.Id,
        Title = FormatTitle(command, uiCulture, AppCulture.Formatting),
        NeutralTitle = FormatTitle(command, CultureInfo.InvariantCulture, CultureInfo.InvariantCulture),
        Shortcut = command.ShortcutResource is { } key ? Resource(key, uiCulture) : string.Empty,
    };

    private static string FormatTitle(PaletteCommand command, CultureInfo? uiCulture, CultureInfo formatting) =>
        string.Format(formatting, Resource(nameof(Strings.QuickSearch_CommandPalette_Format_Title), uiCulture),
            Resource(ShortcutCatalog.CategoryResource(command.Category), uiCulture),
            Resource(command.LabelResource, uiCulture));

    private static string Resource(string key, CultureInfo? culture) =>
        Strings.ResourceManager.GetString(key, culture)!;
}
