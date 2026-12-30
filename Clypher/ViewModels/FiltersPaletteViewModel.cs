using System.ComponentModel;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.ViewModels;

/// <summary>Les deux niveaux de la palette : choix d'une dimension, puis choix
/// d'une valeur dans cette dimension.</summary>
public enum FiltersPaletteLevel
{
    Dimensions,
    Values,
}

/// <summary>Une dimension filtrable de la palette. L'ordre des membres est
/// l'ordre d'affichage ; <see cref="FiltersPaletteViewModel.Dimensions"/> est
/// indexé par ce type.</summary>
public enum FiltersPaletteDimensionKind
{
    Group,
    Type,
    App,
    State,
    Period,
    Sort,
}

/// <summary>Une ligne du niveau dimensions : libellé de la dimension, valeur de
/// filtre courante (libellé, rafraîchi depuis les propriétés du ViewModel de
/// recherche — la barre de filtres et la palette pilotent les mêmes propriétés
/// et restent donc synchronisées).</summary>
public sealed class FiltersPaletteDimension : BaseViewModel
{
    private string _currentValue = string.Empty;

    public required FiltersPaletteDimensionKind Kind { get; init; }

    /// <summary>Clé de ressource du libellé — identité stable, testable sans
    /// asserter un libellé affichable (règle 9).</summary>
    public required string LabelKey { get; init; }

    /// <summary>Libellé résolu à la composition, dans la culture épinglée au
    /// démarrage.</summary>
    public required string Label { get; init; }

    /// <summary>Glyphe Segoe Fluent Icons (zone d'usage privé : jamais dans un
    /// .resx, cf. règle i18n) — rendu par un TextBlock portant la police.</summary>
    public required string Glyph { get; init; }

    /// <summary>Libellé de la valeur de filtre courante (valeur neutre comprise).</summary>
    public string CurrentValue
    {
        get => _currentValue;
        set => SetProperty(ref _currentValue, value);
    }
}

/// <summary>Une ligne du niveau valeurs : un choix possible pour la dimension
/// ouverte. La première valeur de chaque liste est la valeur neutre — la choisir
/// retire le filtre.</summary>
public sealed class FiltersPaletteValue
{
    public required string Label { get; init; }
    public bool IsNeutral { get; init; }

    /// <summary>Vrai sur la valeur « Personnalisé… » : l'activer n'applique aucun filtre,
    /// elle demande l'ouverture du sous-overlay de saisie et la palette reste ouverte.</summary>
    public bool OpensCustomPeriod { get; init; }

    /// <summary>Vrai sur la valeur correspondant à l'état courant du filtre
    /// (marquée d'une coche dans la liste). Recalculé à chaque ouverture de
    /// dimension : la palette referme sur application, l'état ne bouge pas
    /// pendant qu'elle est ouverte.</summary>
    public bool IsCurrent { get; internal set; }

    /// <summary>Valeur à écrire dans la propriété de filtre (ClipGroup,
    /// ContentType?, string ou EntryDeletionFilter — au sens de la dimension).</summary>
    internal object? Payload { get; init; }
}

/// <summary>Une chip de filtre actif : icône de la dimension + texte
/// « dimension : valeur ». Cliquable : le corps rouvre la palette sur sa
/// dimension, la croix retire le filtre.</summary>
public sealed class ActiveFilterChip
{
    public required string Glyph { get; init; }
    public required string Text { get; init; }

    /// <summary>Dimension dont cette chip rend le filtre : le clic rouvre la palette
    /// dessus, la croix remet sa valeur neutre.</summary>
    public required FiltersPaletteDimensionKind Kind { get; init; }
}

/// <summary>
/// Modèle de la palette de filtres (Ctrl+Shift+L) : deux niveaux, dimensions
/// puis valeurs, navigation par index, filtrage par la frappe. Lit et écrit les
/// propriétés de filtre existantes de <see cref="QuickSearchViewModel"/> — aucun
/// état parallèle : la barre de filtres et la palette restent synchronisées.
/// La visibilité de l'overlay vit dans le code-behind (même modèle que la
/// palette de transformations).
/// </summary>
public sealed class FiltersPaletteViewModel : BaseViewModel
{
    private readonly QuickSearchViewModel _owner;

    private FiltersPaletteLevel _level = FiltersPaletteLevel.Dimensions;
    private FiltersPaletteDimension? _openedDimension;
    private string _query = string.Empty;
    private IReadOnlyList<object> _visibleItems = Array.Empty<object>();
    private int _selectedIndex = -1;
    private IReadOnlyList<ActiveFilterChip> _activeChips = Array.Empty<ActiveFilterChip>();

    public FiltersPaletteViewModel(QuickSearchViewModel owner)
    {
        _owner = owner;
        Dimensions =
        [
            new FiltersPaletteDimension
            {
                Kind = FiltersPaletteDimensionKind.Group,
                LabelKey = nameof(Strings.QuickSearch_FiltersPalette_Dim_Group),
                Label = Strings.QuickSearch_FiltersPalette_Dim_Group,
                Glyph = "\uE8B7",
            },
            new FiltersPaletteDimension
            {
                Kind = FiltersPaletteDimensionKind.Type,
                LabelKey = nameof(Strings.QuickSearch_FiltersPalette_Dim_Type),
                Label = Strings.QuickSearch_FiltersPalette_Dim_Type,
                Glyph = "\uE8A5",
            },
            new FiltersPaletteDimension
            {
                Kind = FiltersPaletteDimensionKind.App,
                LabelKey = nameof(Strings.QuickSearch_FiltersPalette_Dim_App),
                Label = Strings.QuickSearch_FiltersPalette_Dim_App,
                Glyph = "\uE71D",
            },
            new FiltersPaletteDimension
            {
                Kind = FiltersPaletteDimensionKind.State,
                LabelKey = nameof(Strings.QuickSearch_FiltersPalette_Dim_State),
                Label = Strings.QuickSearch_FiltersPalette_Dim_State,
                Glyph = "\uE74D",
            },
            new FiltersPaletteDimension
            {
                Kind = FiltersPaletteDimensionKind.Period,
                LabelKey = nameof(Strings.QuickSearch_FiltersPalette_Dim_Period),
                Label = Strings.QuickSearch_FiltersPalette_Dim_Period,
                Glyph = "\uE787",
            },
            new FiltersPaletteDimension
            {
                Kind = FiltersPaletteDimensionKind.Sort,
                LabelKey = nameof(Strings.QuickSearch_FiltersPalette_Dim_Sort),
                Label = Strings.QuickSearch_FiltersPalette_Dim_Sort,
                Glyph = "\uE8CB",
            },
        ];

        owner.PropertyChanged += OnOwnerPropertyChanged;
        RefreshCurrentValues();
        RefreshChips();
    }

    /// <summary>Levé quand l'utilisateur choisit « Personnalisé… » : le code-behind
    /// ouvre le sous-overlay de saisie par-dessus la palette.</summary>
    public event EventHandler? CustomPeriodRequested;

    public IReadOnlyList<FiltersPaletteDimension> Dimensions { get; }

    public FiltersPaletteLevel Level
    {
        get => _level;
        private set => SetProperty(ref _level, value);
    }

    public bool IsDimensionsLevel => Level == FiltersPaletteLevel.Dimensions;
    public bool IsValuesLevel => Level == FiltersPaletteLevel.Values;

    public FiltersPaletteDimension? OpenedDimension
    {
        get => _openedDimension;
        private set => SetProperty(ref _openedDimension, value);
    }

    /// <summary>Titre du niveau valeurs : libellé de la dimension ouverte.</summary>
    public string OpenedDimensionLabel => OpenedDimension?.Label ?? string.Empty;

    /// <summary>La frappe courante, filtrant la liste du niveau courant.</summary>
    public string Query
    {
        get => _query;
        private set => SetProperty(ref _query, value);
    }

    public bool HasQuery => Query.Length > 0;
    public bool HasNoQuery => Query.Length == 0;

    /// <summary>Lignes du niveau courant après filtrage par la frappe : des
    /// <see cref="FiltersPaletteDimension"/> ou des <see cref="FiltersPaletteValue"/>.</summary>
    public IReadOnlyList<object> VisibleItems
    {
        get => _visibleItems;
        private set => SetProperty(ref _visibleItems, value);
    }

    public bool IsEmpty => VisibleItems.Count == 0;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SetProperty(ref _selectedIndex, value);
    }

    /// <summary>Chips des filtres non neutres, dans l'ordre des dimensions.</summary>
    public IReadOnlyList<ActiveFilterChip> ActiveChips
    {
        get => _activeChips;
        private set
        {
            if (SetProperty(ref _activeChips, value))
            {
                OnPropertyChanged(nameof(HasActiveChips));
            }
        }
    }

    public bool HasActiveChips => ActiveChips.Count > 0;

    /// <summary>Ouvre la palette : au niveau dimensions, ou directement au
    /// niveau valeurs de la dimension donnée (raccourcis Ctrl+G/T/E/R).
    /// Réinitialise la frappe et la sélection.</summary>
    public void Open(FiltersPaletteDimensionKind? kind = null)
    {
        Level = kind is not null ? FiltersPaletteLevel.Values : FiltersPaletteLevel.Dimensions;
        OpenedDimension = kind is { } k2 ? Dimensions[(int)k2] : null;
        Query = string.Empty;
        RebuildItems(preserveSelection: false);
    }

    /// <summary>Entrée / → / clic : depuis une dimension, descend au niveau de
    /// ses valeurs ; depuis une valeur, l'applique au filtre correspondant.
    /// Retourne vrai quand une valeur a été appliquée (l'appelant referme la
    /// palette — l'application referme toujours).</summary>
    public bool ActivateCurrent()
    {
        if (SelectedIndex < 0 || SelectedIndex >= VisibleItems.Count) return false;
        return ActivateItem(VisibleItems[SelectedIndex]);
    }

    /// <summary>Clic sur une ligne : même comportement qu'Entrée sur elle.</summary>
    public bool ActivateItem(object item)
    {
        if (item is FiltersPaletteDimension dimension)
        {
            Level = FiltersPaletteLevel.Values;
            OpenedDimension = dimension;
            Query = string.Empty;
            RebuildItems(preserveSelection: false);
            return false;
        }

        if (item is FiltersPaletteValue { OpensCustomPeriod: true })
        {
            CustomPeriodRequested?.Invoke(this, EventArgs.Empty);
            return false; // la palette reste ouverte, le sous-overlay se pose dessus
        }

        if (item is FiltersPaletteValue value && OpenedDimension is { } dim)
        {
            Apply(dim, value);
            return true;
        }
        return false;
    }

    /// <summary>Échap / ← / Retour arrière au niveau valeurs : remonte au niveau
    /// dimensions. No-op au niveau dimensions — l'appelant y ferme la palette.
    /// Retourne vrai si un niveau a été remonté.</summary>
    public bool Back()
    {
        if (Level != FiltersPaletteLevel.Values) return false;
        Level = FiltersPaletteLevel.Dimensions;
        OpenedDimension = null;
        Query = string.Empty;
        RebuildItems(preserveSelection: false);
        return true;
    }

    /// <summary>Croix d'une chip : remet la dimension à sa valeur neutre, ce qui
    /// retire le filtre et fait disparaître la chip. No-op sur une dimension déjà
    /// neutre, et sur le tri (qui n'a pas de valeur neutre et n'a jamais de chip).</summary>
    public void ClearFilter(FiltersPaletteDimensionKind kind)
    {
        switch (kind)
        {
            case FiltersPaletteDimensionKind.Group:
                _owner.SelectedGroup = _owner.FilterGroups.FirstOrDefault(g => g.Id == 0);
                break;
            case FiltersPaletteDimensionKind.Type:
                _owner.ContentTypeFilter = null;
                break;
            case FiltersPaletteDimensionKind.App:
                _owner.SelectedApp = QuickSearchViewModel.AllAppsFilter;
                break;
            case FiltersPaletteDimensionKind.State:
                _owner.DeletionFilter = EntryDeletionFilter.Active;
                break;
            case FiltersPaletteDimensionKind.Period:
                _owner.PeriodFilter = EntryPeriodFilter.All;
                break;
        }
    }

    /// <summary>↑/↓ : déplace la sélection d'un cran, borné aux extrémités.</summary>
    public void MoveSelection(int delta)
    {
        if (VisibleItems.Count == 0) return;
        SelectedIndex = Math.Clamp(SelectedIndex + delta, 0, VisibleItems.Count - 1);
    }

    /// <summary>Caractère imprimable : s'ajoute à la frappe et refiltre la liste
    /// du niveau courant (la sélection suit la ligne sélectionnée si elle
    /// survit au filtre, sinon la première ligne).</summary>
    public void Type(string text)
    {
        Query += text;
        RebuildItems(preserveSelection: true);
    }

    /// <summary>Retour arrière : retire le dernier caractère de la frappe et
    /// refiltre. Retourne faux si la frappe est déjà vide — l'appelant remonte
    /// alors d'un niveau.</summary>
    public bool Erase()
    {
        if (Query.Length == 0) return false;
        Query = Query[..^1];
        RebuildItems(preserveSelection: true);
        return true;
    }

    private void RebuildItems(bool preserveSelection)
    {
        object? selected = preserveSelection && SelectedIndex >= 0 && SelectedIndex < VisibleItems.Count
            ? VisibleItems[SelectedIndex]
            : null;

        IEnumerable<object> source = Level == FiltersPaletteLevel.Values && OpenedDimension is { } dim
            ? BuildValues(dim)
            : Dimensions;
        var items = source
            .Where(item => LabelMatcher.Matches(LabelOf(item), Query, AppCulture.Formatting))
            .ToList();

        var kept = selected is null ? -1 : items.IndexOf(selected);
        VisibleItems = items;
        if (preserveSelection && kept >= 0) SelectedIndex = kept;
        else SelectedIndex = items.Count > 0 ? 0 : -1;

        OnPropertyChanged(nameof(IsDimensionsLevel));
        OnPropertyChanged(nameof(IsValuesLevel));
        OnPropertyChanged(nameof(OpenedDimensionLabel));
        OnPropertyChanged(nameof(HasQuery));
        OnPropertyChanged(nameof(HasNoQuery));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private static string LabelOf(object item) => item switch
    {
        FiltersPaletteDimension d => d.Label,
        FiltersPaletteValue v => v.Label,
        _ => string.Empty,
    };

    private List<FiltersPaletteValue> BuildValues(FiltersPaletteDimension dimension) => dimension.Kind switch
    {
        FiltersPaletteDimensionKind.Group => _owner.FilterGroups
            .Select(g => new FiltersPaletteValue
            {
                Label = g.Name,
                IsNeutral = g.Id == 0,
                IsCurrent = _owner.SelectedGroup?.Id == g.Id,
                Payload = g,
            })
            .ToList(),
        FiltersPaletteDimensionKind.Type =>
        [
            new FiltersPaletteValue { Label = Strings.QuickSearch_TypeFilter_All, IsNeutral = true, IsCurrent = _owner.ContentTypeFilter is null, Payload = null },
            new FiltersPaletteValue { Label = Strings.QuickSearch_TypeFilter_Text, IsCurrent = _owner.ContentTypeFilter == ContentType.Text, Payload = ContentType.Text },
            new FiltersPaletteValue { Label = Strings.QuickSearch_TypeFilter_Image, IsCurrent = _owner.ContentTypeFilter == ContentType.Image, Payload = ContentType.Image },
            new FiltersPaletteValue { Label = Strings.QuickSearch_TypeFilter_Files, IsCurrent = _owner.ContentTypeFilter == ContentType.Files, Payload = ContentType.Files },
        ],
        FiltersPaletteDimensionKind.App => _owner.FilterApps
            .Select(a => new FiltersPaletteValue
            {
                Label = a,
                IsNeutral = a == QuickSearchViewModel.AllAppsFilter,
                IsCurrent = _owner.SelectedApp == a,
                Payload = a,
            })
            .ToList(),
        FiltersPaletteDimensionKind.State =>
        [
            new FiltersPaletteValue { Label = Strings.QuickSearch_StateFilter_Active, IsNeutral = true, IsCurrent = _owner.DeletionFilter == EntryDeletionFilter.Active, Payload = EntryDeletionFilter.Active },
            new FiltersPaletteValue { Label = Strings.QuickSearch_StateFilter_Deleted, IsCurrent = _owner.DeletionFilter == EntryDeletionFilter.Deleted, Payload = EntryDeletionFilter.Deleted },
            new FiltersPaletteValue { Label = Strings.QuickSearch_StateFilter_All, IsCurrent = _owner.DeletionFilter == EntryDeletionFilter.All, Payload = EntryDeletionFilter.All },
        ],
        FiltersPaletteDimensionKind.Period =>
        [
            new FiltersPaletteValue { Label = QuickSearchViewModel.PeriodLabel(EntryPeriodFilter.All), IsNeutral = true, IsCurrent = _owner.PeriodFilter == EntryPeriodFilter.All, Payload = EntryPeriodFilter.All },
            new FiltersPaletteValue { Label = QuickSearchViewModel.PeriodLabel(EntryPeriodFilter.Today), IsCurrent = _owner.PeriodFilter == EntryPeriodFilter.Today, Payload = EntryPeriodFilter.Today },
            new FiltersPaletteValue { Label = QuickSearchViewModel.PeriodLabel(EntryPeriodFilter.Last7Days), IsCurrent = _owner.PeriodFilter == EntryPeriodFilter.Last7Days, Payload = EntryPeriodFilter.Last7Days },
            new FiltersPaletteValue { Label = Strings.QuickSearch_Period_Custom, OpensCustomPeriod = true, IsCurrent = _owner.PeriodFilter == EntryPeriodFilter.Custom, Payload = null },
        ],
        // Aucune valeur neutre : le tri est toujours actif, il n'a pas d'état « retiré ».
        FiltersPaletteDimensionKind.Sort => Enum.GetValues<EntrySortField>()
            .Select(f => new FiltersPaletteValue
            {
                Label = QuickSearchViewModel.SortFieldLabel(f),
                IsCurrent = _owner.SortField == f,
                Payload = f,
            })
            .ToList(),
        _ => [],
    };

    private void Apply(FiltersPaletteDimension dimension, FiltersPaletteValue value)
    {
        switch (dimension.Kind)
        {
            case FiltersPaletteDimensionKind.Group:
                _owner.SelectedGroup = value.Payload as ClipGroup;
                break;
            case FiltersPaletteDimensionKind.Type:
                _owner.ContentTypeFilter = value.Payload as ContentType?;
                break;
            case FiltersPaletteDimensionKind.App:
                _owner.SelectedApp = (string?)value.Payload ?? QuickSearchViewModel.AllAppsFilter;
                break;
            case FiltersPaletteDimensionKind.State:
                _owner.DeletionFilter = (EntryDeletionFilter)value.Payload!;
                break;
            case FiltersPaletteDimensionKind.Period:
                _owner.PeriodFilter = (EntryPeriodFilter)value.Payload!;
                break;
            case FiltersPaletteDimensionKind.Sort:
                _owner.SortField = (EntrySortField)value.Payload!;
                break;
        }
    }

    private void OnOwnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(QuickSearchViewModel.SelectedGroup)
            or nameof(QuickSearchViewModel.ContentTypeFilter)
            or nameof(QuickSearchViewModel.SelectedApp)
            or nameof(QuickSearchViewModel.DeletionFilter)
            or nameof(QuickSearchViewModel.PeriodFilter)
            or nameof(QuickSearchViewModel.SortField)
            or nameof(QuickSearchViewModel.SortDirection)))
        {
            return;
        }
        RefreshCurrentValues();
        RefreshChips();
    }

    private void RefreshCurrentValues()
    {
        foreach (var dimension in Dimensions)
        {
            dimension.CurrentValue = dimension.Kind switch
            {
                FiltersPaletteDimensionKind.Group => _owner.SelectedGroup?.Name ?? string.Empty,
                FiltersPaletteDimensionKind.Type => TypeLabel(_owner.ContentTypeFilter),
                FiltersPaletteDimensionKind.App => _owner.SelectedApp,
                FiltersPaletteDimensionKind.State => StateLabel(_owner.DeletionFilter),
                FiltersPaletteDimensionKind.Period => _owner.CurrentPeriodLabel,
                FiltersPaletteDimensionKind.Sort =>
                    $"{QuickSearchViewModel.SortFieldLabel(_owner.SortField)} {SortGlyph(_owner.SortDirection)}",
                _ => string.Empty,
            };
        }
    }

    private void RefreshChips()
    {
        var chips = new List<ActiveFilterChip>();
        foreach (var dimension in Dimensions)
        {
            if (!IsActive(dimension)) continue;
            chips.Add(new ActiveFilterChip
            {
                Glyph = dimension.Glyph,
                Text = string.Format(AppCulture.Formatting, Strings.QuickSearch_Chip_Format, dimension.Label, dimension.CurrentValue),
                Kind = dimension.Kind,
            });
        }
        ActiveChips = chips;
    }

    private bool IsActive(FiltersPaletteDimension dimension) => dimension.Kind switch
    {
        FiltersPaletteDimensionKind.Group => _owner.SelectedGroup is { Id: > 0 },
        FiltersPaletteDimensionKind.Type => _owner.ContentTypeFilter is not null,
        FiltersPaletteDimensionKind.App => _owner.SelectedApp != QuickSearchViewModel.AllAppsFilter,
        FiltersPaletteDimensionKind.State => _owner.DeletionFilter != EntryDeletionFilter.Active,
        FiltersPaletteDimensionKind.Period => _owner.PeriodFilter != EntryPeriodFilter.All,
        // Le tri n'est pas un filtre : il a un affichage permanent dédié et ne produit
        // jamais de chip, même hors de sa valeur par défaut (décision assumée).
        FiltersPaletteDimensionKind.Sort => false,
        _ => false,
    };

    private static string SortGlyph(SortDirection direction) =>
        direction == SortDirection.Asc ? "↑" : "↓";

    // Switch sur un enum non nullable : un scrutinator nullable (ContentType?)
    // fait sortir le switch en « possible null » sous l'analyse de nullabilité.
    private static string TypeLabel(ContentType? type) =>
        type is { } t ? ContentTypeLabels.Of(t) : Strings.QuickSearch_TypeFilter_All;

    private static string StateLabel(EntryDeletionFilter filter) => filter switch
    {
        EntryDeletionFilter.Active => Strings.QuickSearch_StateFilter_Active,
        EntryDeletionFilter.Deleted => Strings.QuickSearch_StateFilter_Deleted,
        EntryDeletionFilter.All => Strings.QuickSearch_StateFilter_All,
        _ => filter.ToString(),
    };
}
