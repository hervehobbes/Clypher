using System.Globalization;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.ViewModels;

/// <summary>Section de l'aide des raccourcis clavier (F1), dans l'ordre d'affichage.</summary>
public enum ShortcutHelpSection
{
    Navigation,
    Search,
    Actions,
    Window,
}

/// <summary>Une ligne de l'aide F1 : sa section et les clés de ressource de la touche et
/// de la description.</summary>
public sealed record ShortcutHelpLine(ShortcutHelpSection Section, string KeyResource, string DescriptionResource);

/// <summary>Catégorie d'une commande de la palette, affichée devant son libellé.</summary>
public enum PaletteCommandCategory
{
    Entry,
    Filters,
    Preferences,
    Settings,
    Window,
}

/// <summary>Identifiant stable d'une commande de la palette (Ctrl+Shift+P).</summary>
public enum PaletteCommandId
{
    Paste,
    PastePlainText,
    PasteAll,
    PasteAllReversed,
    PasteWithTransforms,
    TogglePin,
    ManageTags,
    EditOrPreview,
    Delete,
    ForceDelete,
    Restore,
    UndoDelete,
    SelectAll,
    RemoveFromGroup,
    FocusSearch,
    FilterByTags,
    OpenFilters,
    FilterByGroup,
    FilterByType,
    FilterByApp,
    FilterByState,
    FilterByPeriod,
    SortBy,
    ToggleSortDirection,
    ResetFilters,
    ShowHelp,
    OpenSettings,
    HideWindow,
    Quit,
    ToggleStartWithWindows,
    ToggleCaptureText,
    ToggleCaptureImages,
    ToggleCaptureFiles,
    ToggleRespectExclusion,
    ToggleCompactDisplay,
    ToggleImageHoverPreview,
    ChooseTheme,
    GoToGeneral,
    GoToMaxHistorySize,
    GoToMaxContentLength,
    GoToMultiPasteSeparator,
    GoToDeletedEntriesRetention,
    GoToCompactDatabase,
    GoToHotkey,
    GoToExcludedApps,
    GoToTransformRules,
    GoToScripts,
    GoToGroups,
    GoToWorkspaces,
    GoToTags,
    GoToImportExport,
    GoToStatistics,
    GoToErrors,
    OpenSettingsFolder,
    AddToGroup,
    MoveToWorkspace,
    ChooseTagSearchMode,
    ChooseWorkspace,
    EmptyTrash,
}

/// <summary>Une commande de la palette : identifiant, catégorie, clé de ressource du
/// libellé et, si elle en a un, clé du raccourci affiché (une clé QuickSearch_Help_Key_*
/// de l'aide F1).</summary>
public sealed record PaletteCommand(PaletteCommandId Id, PaletteCommandCategory Category, string LabelResource, string? ShortcutResource);

/// <summary>Source unique des lignes de l'aide des raccourcis clavier (F1), que
/// ShortcutsHelpView affiche section par section, et des commandes de la palette
/// (Ctrl+Shift+P). La source exécutable des raccourcis reste le switch de
/// QuickSearchWindow.OnPreviewKeyDown.</summary>
public static class ShortcutCatalog
{
    /// <summary>Lignes de l'aide F1, dans l'ordre d'affichage.</summary>
    public static IReadOnlyList<ShortcutHelpLine> HelpLines { get; } =
    [
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_UpDown), nameof(Strings.QuickSearch_Help_Desc_UpDown)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_ShiftUpDown), nameof(Strings.QuickSearch_Help_Desc_ShiftUpDown)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_PageUpDown), nameof(Strings.QuickSearch_Help_Desc_PageUpDown)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_CtrlA), nameof(Strings.QuickSearch_Help_Desc_CtrlA)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_Enter), nameof(Strings.QuickSearch_Help_Desc_Enter)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_ShiftEnter), nameof(Strings.QuickSearch_Help_Desc_ShiftEnter)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_AltEnter), nameof(Strings.QuickSearch_Help_Desc_AltEnter)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_AltShiftEnter), nameof(Strings.QuickSearch_Help_Desc_AltShiftEnter)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_CtrlEnter), nameof(Strings.QuickSearch_Help_Desc_CtrlEnter)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_Ctrl1to0), nameof(Strings.QuickSearch_Help_Desc_Ctrl1to0)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_Del), nameof(Strings.QuickSearch_Help_Desc_Del)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_ShiftDel), nameof(Strings.QuickSearch_Help_Desc_ForceDelete)),
        new(ShortcutHelpSection.Navigation, nameof(Strings.QuickSearch_Help_Key_CtrlZ), nameof(Strings.QuickSearch_Help_Desc_CtrlZ)),

        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlF), nameof(Strings.QuickSearch_Help_Desc_CtrlF)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlShiftL), nameof(Strings.QuickSearch_Help_Desc_CtrlShiftL)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_TagSearch), nameof(Strings.QuickSearch_Help_Desc_TagSearch)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_GroupSearch), nameof(Strings.QuickSearch_Help_Desc_GroupSearch)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_RegexSearch), nameof(Strings.QuickSearch_Help_Desc_RegexSearch)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlSpace), nameof(Strings.QuickSearch_Help_Desc_CtrlSpace)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlG), nameof(Strings.QuickSearch_Help_Desc_CtrlG)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlT), nameof(Strings.QuickSearch_Help_Desc_CtrlT)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlE), nameof(Strings.QuickSearch_Help_Desc_CtrlE)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlR), nameof(Strings.QuickSearch_Help_Desc_CtrlR)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlS), nameof(Strings.QuickSearch_Help_Desc_CtrlS)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_CtrlShiftS), nameof(Strings.QuickSearch_Help_Desc_CtrlShiftS)),
        new(ShortcutHelpSection.Search, nameof(Strings.QuickSearch_Help_Key_ShiftF11), nameof(Strings.QuickSearch_Help_Desc_ShiftF11)),

        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_CtrlP), nameof(Strings.QuickSearch_Help_Desc_CtrlP)),
        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_CtrlI), nameof(Strings.QuickSearch_Help_Desc_CtrlI)),
        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_CtrlD), nameof(Strings.QuickSearch_Help_Desc_CtrlD)),
        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_CtrlShiftD), nameof(Strings.QuickSearch_Help_Desc_ForceDelete)),
        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_CtrlShiftR), nameof(Strings.QuickSearch_Help_Desc_CtrlShiftR)),
        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_F3), nameof(Strings.QuickSearch_Help_Desc_F3)),
        new(ShortcutHelpSection.Actions, nameof(Strings.QuickSearch_Help_Key_Apps), nameof(Strings.QuickSearch_Help_Desc_Apps)),

        new(ShortcutHelpSection.Window, nameof(Strings.QuickSearch_Help_Key_F1), nameof(Strings.QuickSearch_Help_Desc_F1)),
        new(ShortcutHelpSection.Window, nameof(Strings.QuickSearch_Help_Key_CtrlShiftP), nameof(Strings.QuickSearch_Help_Desc_CtrlShiftP)),
        new(ShortcutHelpSection.Window, nameof(Strings.QuickSearch_Help_Key_CtrlW), nameof(Strings.QuickSearch_Help_Desc_CtrlW)),
        new(ShortcutHelpSection.Window, nameof(Strings.QuickSearch_Help_Key_CtrlO), nameof(Strings.QuickSearch_Help_Desc_CtrlO)),
        new(ShortcutHelpSection.Window, nameof(Strings.QuickSearch_Help_Key_CtrlQ), nameof(Strings.QuickSearch_Help_Desc_CtrlQ)),
        new(ShortcutHelpSection.Window, nameof(Strings.QuickSearch_Help_Key_Esc), nameof(Strings.QuickSearch_Help_Desc_Esc)),
    ];

    // Propriétés calculées à chaque lecture, pas des champs initialisés au chargement du
    // type : la vue les lit après App.PinCultures, qui épingle Strings.Culture.

    /// <summary>Lignes de la section Navigation, dans la culture épinglée.</summary>
    public static IReadOnlyList<RaccourciAide> NavigationRows => Rows(ShortcutHelpSection.Navigation, Strings.Culture);

    /// <summary>Lignes de la section Recherche et filtres, dans la culture épinglée.</summary>
    public static IReadOnlyList<RaccourciAide> SearchRows => Rows(ShortcutHelpSection.Search, Strings.Culture);

    /// <summary>Lignes de la section Actions, dans la culture épinglée.</summary>
    public static IReadOnlyList<RaccourciAide> ActionsRows => Rows(ShortcutHelpSection.Actions, Strings.Culture);

    /// <summary>Lignes de la section Fenêtre, dans la culture épinglée.</summary>
    public static IReadOnlyList<RaccourciAide> WindowRows => Rows(ShortcutHelpSection.Window, Strings.Culture);

    /// <summary>Lignes d'une section, dans l'ordre du catalogue, résolues dans la culture
    /// donnée (null : culture d'interface courante).</summary>
    public static IReadOnlyList<RaccourciAide> Rows(ShortcutHelpSection section, CultureInfo? culture) =>
        HelpLines
            .Where(l => l.Section == section)
            .Select(l => new RaccourciAide
            {
                Touche = Strings.ResourceManager.GetString(l.KeyResource, culture)!,
                Description = Strings.ResourceManager.GetString(l.DescriptionResource, culture)!,
            })
            .ToList();

    /// <summary>Commandes de la palette, dans l'ordre d'affichage.</summary>
    public static IReadOnlyList<PaletteCommand> PaletteCommands { get; } =
    [
        new(PaletteCommandId.Paste, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_Paste), nameof(Strings.QuickSearch_Help_Key_Enter)),
        new(PaletteCommandId.PastePlainText, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_PastePlainText), nameof(Strings.QuickSearch_Help_Key_ShiftEnter)),
        new(PaletteCommandId.PasteAll, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_PasteAll), nameof(Strings.QuickSearch_Help_Key_AltEnter)),
        new(PaletteCommandId.PasteAllReversed, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_PasteAllReversed), nameof(Strings.QuickSearch_Help_Key_AltShiftEnter)),
        new(PaletteCommandId.PasteWithTransforms, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_PasteWithTransforms), nameof(Strings.QuickSearch_Help_Key_CtrlEnter)),
        new(PaletteCommandId.TogglePin, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_TogglePin), nameof(Strings.QuickSearch_Help_Key_CtrlP)),
        new(PaletteCommandId.ManageTags, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_ManageTags), nameof(Strings.QuickSearch_Help_Key_CtrlI)),
        new(PaletteCommandId.EditOrPreview, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_EditOrPreview), nameof(Strings.QuickSearch_Help_Key_F3)),
        new(PaletteCommandId.Delete, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_Delete), nameof(Strings.QuickSearch_Help_Key_CtrlD)),
        new(PaletteCommandId.ForceDelete, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_ForceDelete), nameof(Strings.QuickSearch_Help_Key_CtrlShiftD)),
        new(PaletteCommandId.Restore, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_Restore), nameof(Strings.QuickSearch_Help_Key_CtrlShiftR)),
        new(PaletteCommandId.UndoDelete, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_UndoDelete), nameof(Strings.QuickSearch_Help_Key_CtrlZ)),
        new(PaletteCommandId.EmptyTrash, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_EmptyTrash), null),
        new(PaletteCommandId.SelectAll, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_SelectAll), nameof(Strings.QuickSearch_Help_Key_CtrlA)),
        new(PaletteCommandId.AddToGroup, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_AddToGroup), null),
        new(PaletteCommandId.MoveToWorkspace, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_MoveToWorkspace), null),
        new(PaletteCommandId.RemoveFromGroup, PaletteCommandCategory.Entry, nameof(Strings.QuickSearch_CommandPalette_Cmd_RemoveFromGroup), null),

        new(PaletteCommandId.FocusSearch, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FocusSearch), nameof(Strings.QuickSearch_Help_Key_CtrlF)),
        new(PaletteCommandId.FilterByTags, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FilterByTags), null),
        new(PaletteCommandId.OpenFilters, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_OpenFilters), nameof(Strings.QuickSearch_Help_Key_CtrlShiftL)),
        new(PaletteCommandId.FilterByGroup, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FilterByGroup), nameof(Strings.QuickSearch_Help_Key_CtrlG)),
        new(PaletteCommandId.FilterByType, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FilterByType), nameof(Strings.QuickSearch_Help_Key_CtrlT)),
        new(PaletteCommandId.FilterByApp, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FilterByApp), nameof(Strings.QuickSearch_Help_Key_CtrlE)),
        new(PaletteCommandId.FilterByState, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FilterByState), nameof(Strings.QuickSearch_Help_Key_CtrlR)),
        new(PaletteCommandId.FilterByPeriod, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_FilterByPeriod), null),
        new(PaletteCommandId.SortBy, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_SortBy), nameof(Strings.QuickSearch_Help_Key_CtrlS)),
        new(PaletteCommandId.ToggleSortDirection, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleSortDirection), nameof(Strings.QuickSearch_Help_Key_CtrlShiftS)),
        new(PaletteCommandId.ResetFilters, PaletteCommandCategory.Filters, nameof(Strings.QuickSearch_CommandPalette_Cmd_ResetFilters), nameof(Strings.QuickSearch_Help_Key_ShiftF11)),

        new(PaletteCommandId.ShowHelp, PaletteCommandCategory.Window, nameof(Strings.QuickSearch_CommandPalette_Cmd_ShowHelp), nameof(Strings.QuickSearch_Help_Key_F1)),
        new(PaletteCommandId.OpenSettings, PaletteCommandCategory.Window, nameof(Strings.QuickSearch_CommandPalette_Cmd_OpenSettings), nameof(Strings.QuickSearch_Help_Key_CtrlO)),
        new(PaletteCommandId.HideWindow, PaletteCommandCategory.Window, nameof(Strings.QuickSearch_CommandPalette_Cmd_HideWindow), null),
        new(PaletteCommandId.Quit, PaletteCommandCategory.Window, nameof(Strings.QuickSearch_CommandPalette_Cmd_Quit), nameof(Strings.QuickSearch_Help_Key_CtrlQ)),
        new(PaletteCommandId.ChooseWorkspace, PaletteCommandCategory.Window, nameof(Strings.QuickSearch_CommandPalette_Cmd_ChooseWorkspace), nameof(Strings.QuickSearch_Help_Key_CtrlW)),

        new(PaletteCommandId.ChooseTheme, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ChooseTheme), null),
        new(PaletteCommandId.ChooseTagSearchMode, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ChooseTagSearchMode), null),
        new(PaletteCommandId.ToggleStartWithWindows, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleStartWithWindows), null),
        new(PaletteCommandId.ToggleCaptureText, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleCaptureText), null),
        new(PaletteCommandId.ToggleCaptureImages, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleCaptureImages), null),
        new(PaletteCommandId.ToggleCaptureFiles, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleCaptureFiles), null),
        new(PaletteCommandId.ToggleRespectExclusion, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleRespectExclusion), null),
        new(PaletteCommandId.ToggleCompactDisplay, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleCompactDisplay), null),
        new(PaletteCommandId.ToggleImageHoverPreview, PaletteCommandCategory.Preferences, nameof(Strings.QuickSearch_CommandPalette_Cmd_ToggleImageHoverPreview), null),

        new(PaletteCommandId.GoToGeneral, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToGeneral), null),
        new(PaletteCommandId.GoToMaxHistorySize, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToMaxHistorySize), null),
        new(PaletteCommandId.GoToMaxContentLength, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToMaxContentLength), null),
        new(PaletteCommandId.GoToMultiPasteSeparator, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToMultiPasteSeparator), null),
        new(PaletteCommandId.GoToDeletedEntriesRetention, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToDeletedEntriesRetention), null),
        new(PaletteCommandId.GoToCompactDatabase, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToCompactDatabase), null),
        new(PaletteCommandId.GoToHotkey, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToHotkey), null),
        new(PaletteCommandId.GoToExcludedApps, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToExcludedApps), null),
        new(PaletteCommandId.GoToTransformRules, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToTransformRules), null),
        new(PaletteCommandId.GoToScripts, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToScripts), null),
        new(PaletteCommandId.GoToGroups, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToGroups), null),
        new(PaletteCommandId.GoToWorkspaces, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToWorkspaces), null),
        new(PaletteCommandId.GoToTags, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToTags), null),
        new(PaletteCommandId.GoToImportExport, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToImportExport), null),
        new(PaletteCommandId.GoToStatistics, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToStatistics), null),
        new(PaletteCommandId.GoToErrors, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_GoToErrors), null),
        new(PaletteCommandId.OpenSettingsFolder, PaletteCommandCategory.Settings, nameof(Strings.QuickSearch_CommandPalette_Cmd_OpenSettingsFolder), null),
    ];

    /// <summary>Clé de ressource du libellé d'une catégorie de la palette.</summary>
    public static string CategoryResource(PaletteCommandCategory category) => category switch
    {
        PaletteCommandCategory.Entry => nameof(Strings.QuickSearch_CommandPalette_Category_Entry),
        PaletteCommandCategory.Filters => nameof(Strings.QuickSearch_CommandPalette_Category_Filters),
        PaletteCommandCategory.Preferences => nameof(Strings.QuickSearch_CommandPalette_Category_Preferences),
        PaletteCommandCategory.Settings => nameof(Strings.QuickSearch_CommandPalette_Category_Settings),
        PaletteCommandCategory.Window => nameof(Strings.QuickSearch_CommandPalette_Category_Window),
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };
}
