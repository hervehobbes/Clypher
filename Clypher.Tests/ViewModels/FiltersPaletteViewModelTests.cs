using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

/// <summary>
/// Modèle de la palette de filtres : navigation entre niveaux, application d'une
/// valeur sur la propriété de filtre correspondante (valeur neutre = filtre
/// retiré), filtrage par la frappe, synchronisation avec un changement venu de la
/// barre de filtres. Les assertions portent sur des clés, des codes ou des
/// payloads — jamais sur un libellé affichable (règle 9).
/// </summary>
public class FiltersPaletteViewModelTests
{
    private static readonly string[] SourceAppsNotepad = ["Notepad"];
    private readonly Mock<IClipboardService> _serviceMock = new();
    private readonly Mock<IConfirmationDialogService> _confirmationDialogServiceMock = new();
    private readonly Mock<IClipGroupRepository> _groupRepositoryMock = new();
    private readonly QuickSearchViewModel _sut;

    public FiltersPaletteViewModelTests()
    {
        _serviceMock
            .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([], false, 0));
        _confirmationDialogServiceMock
            .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(true);
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Empty<ClipGroup>());
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<string>());

        // Settings en mémoire (constructeur interne « for testing only ») : les
        // setters de filtre persistent sinon dans le vrai settings.json et
        // polluent les instances des tests suivants.
        _sut = new QuickSearchViewModel(
            _serviceMock.Object,
            _confirmationDialogServiceMock.Object,
            _groupRepositoryMock.Object,
            new AppSettingsService(new AppSettings()),
            Mock.Of<INotificationService>());
    }

    private Clypher.ViewModels.FiltersPaletteViewModel Palette => _sut.FiltersPalette;

    [Fact]
    public void Open_SansDimension_ListeLesSixDimensionsAuNiveauDimensions()
    {
        Palette.Open();

        Assert.Equal(FiltersPaletteLevel.Dimensions, Palette.Level);
        Assert.Null(Palette.OpenedDimension);
        Assert.Equal(6, Palette.VisibleItems.Count);
        Assert.All(Palette.VisibleItems, item => Assert.IsType<FiltersPaletteDimension>(item));
        Assert.Equal(0, Palette.SelectedIndex);
        Assert.Equal(string.Empty, Palette.Query);
    }

    [Fact]
    public void Dimensions_PrennentLeurLibelleDeRessourceDansLOrdreDuKind()
    {
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_Group),
            Palette.Dimensions[(int)FiltersPaletteDimensionKind.Group].LabelKey);
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_Type),
            Palette.Dimensions[(int)FiltersPaletteDimensionKind.Type].LabelKey);
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_App),
            Palette.Dimensions[(int)FiltersPaletteDimensionKind.App].LabelKey);
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_State),
            Palette.Dimensions[(int)FiltersPaletteDimensionKind.State].LabelKey);
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_Period),
            Palette.Dimensions[(int)FiltersPaletteDimensionKind.Period].LabelKey);
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_Sort),
            Palette.Dimensions[(int)FiltersPaletteDimensionKind.Sort].LabelKey);
    }

    [Fact]
    public void Open_AvecDimension_OuvreDirectementAuNiveauValeurs()
    {
        Palette.Open(FiltersPaletteDimensionKind.Type);

        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
        Assert.Equal(FiltersPaletteDimensionKind.Type, Palette.OpenedDimension?.Kind);
        Assert.All(Palette.VisibleItems, item => Assert.IsType<FiltersPaletteValue>(item));
        // Valeur neutre en tête, puis les trois types filtrables.
        Assert.Equal(4, Palette.VisibleItems.Count);
        Assert.True(((FiltersPaletteValue)Palette.VisibleItems[0]).IsNeutral);
    }

    [Fact]
    public void ActivateCurrent_DepuisUneDimension_DescendAuNiveauValeurs()
    {
        Palette.Open();
        Palette.SelectedIndex = (int)FiltersPaletteDimensionKind.Type;

        var applied = Palette.ActivateCurrent();

        Assert.False(applied);
        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
        Assert.Equal(FiltersPaletteDimensionKind.Type, Palette.OpenedDimension?.Kind);
        // La frappe est remise à zéro entre les niveaux.
        Assert.Equal(string.Empty, Palette.Query);
    }

    [Fact]
    public void ActivateCurrent_DepuisUneValeur_AppliqueLeFiltreEtRetourneVrai()
    {
        Palette.Open(FiltersPaletteDimensionKind.Type);
        Palette.SelectedIndex = 2; // Image

        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Equal(ContentType.Image, _sut.ContentTypeFilter);
    }

    [Fact]
    public void ActivateCurrent_ValeurNeutre_RetireLeFiltre()
    {
        _sut.ContentTypeFilter = ContentType.Image;

        Palette.Open(FiltersPaletteDimensionKind.Type);
        Palette.SelectedIndex = 0; // valeur neutre « Tous »
        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Null(_sut.ContentTypeFilter);
        Assert.False(Palette.HasActiveChips);
    }

    [Fact]
    public void Type_FiltreLesValeursDuNiveauCourant()
    {
        Palette.Open(FiltersPaletteDimensionKind.Type);

        Palette.Type("ima");

        var item = Assert.IsType<FiltersPaletteValue>(Assert.Single(Palette.VisibleItems));
        Assert.Equal(ContentType.Image, item.Payload);
        Assert.Equal(0, Palette.SelectedIndex);
    }

    [Fact]
    public void Type_FiltreLesDimensionsDuNiveauCourant()
    {
        Palette.Open();

        Palette.Type("app");

        var item = Assert.IsType<FiltersPaletteDimension>(Assert.Single(Palette.VisibleItems));
        Assert.Equal(FiltersPaletteDimensionKind.App, item.Kind);
    }

    [Fact]
    public void Type_SansCorrespondance_ListeVideEtSelectionRemise()
    {
        Palette.Open();

        Palette.Type("zzz");

        Assert.Empty(Palette.VisibleItems);
        Assert.True(Palette.IsEmpty);
        Assert.Equal(-1, Palette.SelectedIndex);
    }

    [Fact]
    public void Back_DepuisValeurs_RemonteAuxDimensionsEtVideLaFrappe()
    {
        Palette.Open();
        Palette.SelectedIndex = (int)FiltersPaletteDimensionKind.Group;
        Assert.False(Palette.ActivateCurrent());
        Palette.Type("x");

        var wentUp = Palette.Back();

        Assert.True(wentUp);
        Assert.Equal(FiltersPaletteLevel.Dimensions, Palette.Level);
        Assert.Null(Palette.OpenedDimension);
        Assert.Equal(string.Empty, Palette.Query);
    }

    [Fact]
    public void Back_DepuisDimensions_EstUnNoOpEtRetourneFaux()
    {
        Palette.Open();

        Assert.False(Palette.Back());
        Assert.Equal(FiltersPaletteLevel.Dimensions, Palette.Level);
    }

    [Fact]
    public void Erase_AvecFrappe_RetireLeDernierCaractereEtRefiltre()
    {
        Palette.Open(FiltersPaletteDimensionKind.Type);
        Palette.Type("imag");

        var erased = Palette.Erase();

        Assert.True(erased);
        Assert.Equal("ima", Palette.Query);
        var item = Assert.IsType<FiltersPaletteValue>(Assert.Single(Palette.VisibleItems));
        Assert.Equal(ContentType.Image, item.Payload);
        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
        Assert.Equal(FiltersPaletteDimensionKind.Type, Palette.OpenedDimension?.Kind);
    }

    [Fact]
    public void Erase_DernierCaractere_ReafficheLaListeComplete()
    {
        Palette.Open(FiltersPaletteDimensionKind.Type);
        Palette.Type("i");

        var erased = Palette.Erase();

        Assert.True(erased);
        Assert.Equal(string.Empty, Palette.Query);
        Assert.True(Palette.HasNoQuery);
        Assert.Equal(4, Palette.VisibleItems.Count);
        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
    }

    [Fact]
    public void Erase_FrappeVide_RetourneFauxEtNeToucheNiAuNiveauNiALaListe()
    {
        Palette.Open(FiltersPaletteDimensionKind.Type);

        var erased = Palette.Erase();

        Assert.False(erased);
        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
        Assert.Equal(string.Empty, Palette.Query);
        Assert.Equal(4, Palette.VisibleItems.Count);
    }

    [Fact]
    public void MoveSelection_BorneAuxExtremites()
    {
        Palette.Open(FiltersPaletteDimensionKind.State);

        Palette.MoveSelection(-5);
        Assert.Equal(0, Palette.SelectedIndex);
        Palette.MoveSelection(+5);
        Assert.Equal(Palette.VisibleItems.Count - 1, Palette.SelectedIndex);
    }

    [Fact]
    public async Task Apply_ValeurDeGroupe_EcritSelectedGroup()
    {
        var groups = new List<ClipGroup> { new() { Id = 1, Name = "G1" }, new() { Id = 2, Name = "G2" } };
        _groupRepositoryMock.Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(groups);
        await _sut.RefreshAvailableGroupsAsync();

        Palette.Open(FiltersPaletteDimensionKind.Group);
        Palette.SelectedIndex = 1; // G1
        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Equal(1, _sut.SelectedGroup?.Id);
        Assert.True(Palette.HasActiveChips);
    }

    [Fact]
    public async Task Apply_ValeurNeutreDeGroupe_RemetSelectedGroupSurTous()
    {
        var groups = new List<ClipGroup> { new() { Id = 1, Name = "G1" } };
        _groupRepositoryMock.Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(groups);
        await _sut.RefreshAvailableGroupsAsync();
        _sut.SelectedGroup = groups[0];

        Palette.Open(FiltersPaletteDimensionKind.Group);
        Palette.SelectedIndex = 0; // sentinelle « Tous »
        Palette.ActivateCurrent();

        Assert.Equal(0, _sut.SelectedGroup?.Id);
        Assert.False(Palette.HasActiveChips);
    }

    [Fact]
    public async Task Apply_ValeurDApplication_EcritSelectedApp()
    {
        _serviceMock.Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>())).ReturnsAsync(SourceAppsNotepad);
        await _sut.RefreshAvailableAppsAsync();

        Palette.Open(FiltersPaletteDimensionKind.App);
        Palette.SelectedIndex = 1; // Notepad
        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Equal("Notepad", _sut.SelectedApp);
        Assert.True(Palette.HasActiveChips);
    }

    [Fact]
    public void Apply_ValeurEtat_EcritDeletionFilter()
    {
        Palette.Open(FiltersPaletteDimensionKind.State);
        Palette.SelectedIndex = 1; // Supprimés
        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Equal(EntryDeletionFilter.Deleted, _sut.DeletionFilter);
    }

    [Fact]
    public void BarChange_LaPaletteSuit_EtatCourantMarkeEtChipAJour()
    {
        // Changement venu de la barre (la ComboBox écrit la propriété directement).
        _sut.DeletionFilter = EntryDeletionFilter.Deleted;

        // Chip apparue sans rouvrir la palette.
        Assert.True(Palette.HasActiveChips);
        Assert.Single(Palette.ActiveChips);

        // Le niveau valeurs marque bien la valeur courante.
        Palette.Open(FiltersPaletteDimensionKind.State);
        var current = Palette.VisibleItems.Cast<FiltersPaletteValue>().Single(v => v.IsCurrent);
        Assert.Equal(EntryDeletionFilter.Deleted, current.Payload);

        // La valeur neutre (Active, en tête) retire le filtre.
        Palette.SelectedIndex = 0;
        Palette.ActivateCurrent();
        Assert.Equal(EntryDeletionFilter.Active, _sut.DeletionFilter);
        Assert.False(Palette.HasActiveChips);
    }

    [Fact]
    public void BarChange_SurLesQuatreDimensions_LesChipsSuiventUneParUne()
    {
        Assert.False(Palette.HasActiveChips);

        _sut.ContentTypeFilter = ContentType.Text;
        Assert.Single(Palette.ActiveChips);

        _sut.SelectedApp = "Notepad";
        Assert.Equal(2, Palette.ActiveChips.Count);

        _sut.ContentTypeFilter = null;
        _sut.SelectedApp = QuickSearchViewModel.AllAppsFilter;
        Assert.False(Palette.HasActiveChips);
    }

    [Fact]
    public void Dimensions_LeTriEstLaSixiemeEtDerniereDimension()
    {
        // L'enum indexe Dimensions (Open utilise Dimensions[(int)kind]) : l'ordre est
        // un contrat, pas un détail de présentation.
        Assert.Equal(6, Palette.Dimensions.Count);
        var last = Palette.Dimensions[^1];
        Assert.Equal(FiltersPaletteDimensionKind.Sort, last.Kind);
        Assert.Equal(nameof(Strings.QuickSearch_FiltersPalette_Dim_Sort), last.LabelKey);
    }

    [Fact]
    public void Open_AvecDimensionPeriode_ListeLesTroisPresetsEtPersonnalise()
    {
        Palette.Open(FiltersPaletteDimensionKind.Period);

        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
        var valeurs = Palette.VisibleItems.Cast<FiltersPaletteValue>().ToList();
        Assert.Equal(4, valeurs.Count);
        Assert.True(valeurs[0].IsNeutral);
        Assert.Equal(
            new[] { EntryPeriodFilter.All, EntryPeriodFilter.Today, EntryPeriodFilter.Last7Days },
            valeurs.Take(3).Select(v => (EntryPeriodFilter)v.Payload!));
        // « Personnalisé… » en dernier : pas de payload, elle ouvre le sous-overlay.
        Assert.True(valeurs[3].OpensCustomPeriod);
        Assert.Null(valeurs[3].Payload);
    }

    [Fact]
    public void ActivateCurrent_ValeurPeriode_EcritLeFiltreEtProduitUneChip()
    {
        Palette.Open(FiltersPaletteDimensionKind.Period);
        Palette.SelectedIndex = Palette.VisibleItems
            .Cast<FiltersPaletteValue>()
            .ToList()
            .FindIndex(v => (EntryPeriodFilter)v.Payload! == EntryPeriodFilter.Today);

        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Equal(EntryPeriodFilter.Today, _sut.PeriodFilter);
        // Contraste voulu avec le tri : la période est un filtre, elle a une chip.
        var chip = Assert.Single(Palette.ActiveChips);
        Assert.Equal(FiltersPaletteDimensionKind.Period, chip.Kind);
    }

    [Fact]
    public void ClearFilter_Periode_RemetToutesLesDates()
    {
        _sut.PeriodFilter = EntryPeriodFilter.Last7Days;
        Assert.Single(Palette.ActiveChips);

        Palette.ClearFilter(FiltersPaletteDimensionKind.Period);

        Assert.Equal(EntryPeriodFilter.All, _sut.PeriodFilter);
        Assert.Empty(Palette.ActiveChips);
    }

    [Fact]
    public void ActivateCurrent_Personnalise_NeFermePasLaPaletteEtLeveLEvenement()
    {
        Palette.Open(FiltersPaletteDimensionKind.Period);
        Palette.SelectedIndex = Palette.VisibleItems
            .Cast<FiltersPaletteValue>()
            .ToList()
            .FindIndex(v => v.OpensCustomPeriod);
        var demandes = 0;
        Palette.CustomPeriodRequested += (_, _) => demandes++;

        var applied = Palette.ActivateCurrent();

        // Faux = la palette reste ouverte : le sous-overlay de saisie se pose dessus.
        Assert.False(applied);
        Assert.Equal(1, demandes);
        Assert.Equal(EntryPeriodFilter.All, _sut.PeriodFilter);
    }

    [Fact]
    public void ApplyCustomPeriod_EcritLesBornesEtProduitUneChip()
    {
        var debut = new DateTime(2026, 9, 1);
        var fin = new DateTime(2026, 9, 14);

        _sut.ApplyCustomPeriod(debut, fin);

        Assert.Equal(EntryPeriodFilter.Custom, _sut.PeriodFilter);
        Assert.Equal(debut, _sut.PeriodFrom);
        Assert.Equal(fin, _sut.PeriodTo);
        var chip = Assert.Single(Palette.ActiveChips);
        Assert.Equal(FiltersPaletteDimensionKind.Period, chip.Kind);
    }

    [Fact]
    public void ClearFilter_Periode_DepuisPersonnalise_RemetToutesLesDates()
    {
        _sut.ApplyCustomPeriod(new DateTime(2026, 9, 1), new DateTime(2026, 9, 14));
        Assert.Single(Palette.ActiveChips);

        Palette.ClearFilter(FiltersPaletteDimensionKind.Period);

        Assert.Equal(EntryPeriodFilter.All, _sut.PeriodFilter);
        Assert.Empty(Palette.ActiveChips);
    }

    [Fact]
    public void Open_AvecDimensionTri_ListeLesSixChampsDeTri()
    {
        Palette.Open(FiltersPaletteDimensionKind.Sort);

        Assert.Equal(FiltersPaletteLevel.Values, Palette.Level);
        Assert.Equal(
            Enum.GetValues<EntrySortField>(),
            Palette.VisibleItems.Cast<FiltersPaletteValue>().Select(v => v.Payload).Cast<EntrySortField>());
    }

    [Fact]
    public void ActivateCurrent_ValeurTri_EcritSortFieldEtRefermeLaPalette()
    {
        Palette.Open(FiltersPaletteDimensionKind.Sort);
        Palette.SelectedIndex = Palette.VisibleItems
            .Cast<FiltersPaletteValue>()
            .ToList()
            .FindIndex(v => (EntrySortField)v.Payload! == EntrySortField.PasteCount);

        var applied = Palette.ActivateCurrent();

        Assert.True(applied);
        Assert.Equal(EntrySortField.PasteCount, _sut.SortField);
    }

    [Fact]
    public void Tri_QuelQueSoitSonEtat_NeProduitJamaisDeChip()
    {
        _sut.SortField = EntrySortField.Content;
        _sut.SortDirection = SortDirection.Asc;

        Assert.False(Palette.HasActiveChips);
        Assert.Empty(Palette.ActiveChips);

        // Un vrai filtre à côté : une seule chip, et ce n'est pas celle du tri.
        _sut.ContentTypeFilter = ContentType.Image;
        var chip = Assert.Single(Palette.ActiveChips);
        Assert.Equal(Palette.Dimensions[(int)FiltersPaletteDimensionKind.Type].Glyph, chip.Glyph);
    }

    [Fact]
    public void BarChange_Tri_MetAJourLaValeurCouranteDeLaDimensionSansCreerDeChip()
    {
        var sort = Palette.Dimensions[(int)FiltersPaletteDimensionKind.Sort];

        _sut.SortField = EntrySortField.SourceApp;
        Assert.Contains(QuickSearchViewModel.SortFieldLabel(EntrySortField.SourceApp), sort.CurrentValue);

        // Ctrl+Shift+S écrit SortDirection seule : la ligne Tri doit suivre aussi.
        _sut.SortDirection = SortDirection.Asc;
        Assert.EndsWith("↑", sort.CurrentValue);

        Assert.False(Palette.HasActiveChips);
    }

    [Fact]
    public void Chips_SuiventLOrdreDesDimensions_QuelQueSoitLOrdreDePose()
    {
        // Pose dans l'ordre inverse des dimensions : sans le contrat « RefreshChips
        // itère Dimensions », les chips sortiraient dans l'ordre de pose.
        _sut.DeletionFilter = EntryDeletionFilter.Deleted;
        _sut.SelectedApp = "Notepad";
        _sut.ContentTypeFilter = ContentType.Image;

        Assert.Equal(
            new[] { FiltersPaletteDimensionKind.Type, FiltersPaletteDimensionKind.App, FiltersPaletteDimensionKind.State },
            Palette.ActiveChips.Select(c => c.Kind));
    }

    [Fact]
    public void Chips_PortentLeKindDeLeurDimension()
    {
        _sut.ContentTypeFilter = ContentType.Image;

        var chip = Assert.Single(Palette.ActiveChips);
        Assert.Equal(FiltersPaletteDimensionKind.Type, chip.Kind);
    }

    [Theory]
    [InlineData(FiltersPaletteDimensionKind.Group)]
    [InlineData(FiltersPaletteDimensionKind.Type)]
    [InlineData(FiltersPaletteDimensionKind.App)]
    [InlineData(FiltersPaletteDimensionKind.State)]
    public async Task ClearFilter_RetireLeFiltreEtSaChip(FiltersPaletteDimensionKind kind)
    {
        await PoserLeFiltreAsync(kind);
        Assert.Single(Palette.ActiveChips);

        Palette.ClearFilter(kind);

        Assert.Empty(Palette.ActiveChips);
        switch (kind)
        {
            case FiltersPaletteDimensionKind.Group:
                Assert.Equal(0, _sut.SelectedGroup?.Id);
                break;
            case FiltersPaletteDimensionKind.Type:
                Assert.Null(_sut.ContentTypeFilter);
                break;
            case FiltersPaletteDimensionKind.App:
                Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.SelectedApp);
                break;
            case FiltersPaletteDimensionKind.State:
                Assert.Equal(EntryDeletionFilter.Active, _sut.DeletionFilter);
                break;
        }
    }

    [Fact]
    public void ClearFilter_SurUneDimensionDejaNeutre_NeChangeRien()
    {
        Palette.ClearFilter(FiltersPaletteDimensionKind.Type);

        Assert.Empty(Palette.ActiveChips);
        Assert.Null(_sut.ContentTypeFilter);
    }

    [Fact]
    public void ClearFilter_NeTouchePasAuxAutresDimensions()
    {
        _sut.ContentTypeFilter = ContentType.Image;
        _sut.DeletionFilter = EntryDeletionFilter.Deleted;

        Palette.ClearFilter(FiltersPaletteDimensionKind.Type);

        var chip = Assert.Single(Palette.ActiveChips);
        Assert.Equal(FiltersPaletteDimensionKind.State, chip.Kind);
    }

    private async Task PoserLeFiltreAsync(FiltersPaletteDimensionKind kind)
    {
        switch (kind)
        {
            case FiltersPaletteDimensionKind.Group:
                var groups = new List<ClipGroup> { new() { Id = 1, Name = "G1" } };
                _groupRepositoryMock.Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(groups);
                await _sut.RefreshAvailableGroupsAsync();
                _sut.SelectedGroup = groups[0];
                break;
            case FiltersPaletteDimensionKind.Type:
                _sut.ContentTypeFilter = ContentType.Image;
                break;
            case FiltersPaletteDimensionKind.App:
                _sut.SelectedApp = "Notepad";
                break;
            case FiltersPaletteDimensionKind.State:
                _sut.DeletionFilter = EntryDeletionFilter.Deleted;
                break;
        }
    }
}
