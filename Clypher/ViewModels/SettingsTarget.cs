namespace Clypher.ViewModels;

/// <summary>Onglet de la fenêtre Paramètres.</summary>
public enum SettingsTab
{
    General,
    Hotkey,
    ExcludedApps,
    TransformRules,
    Scripts,
    Groups,
    Workspaces,
    Tags,
    ImportExport,
    Statistics,
    Errors,
}

/// <summary>Contrôle des Paramètres que la palette de commandes sait focaliser.</summary>
public enum SettingsField
{
    MaxHistorySize,
    MaxContentLength,
    MultiPasteSeparator,
    DeletedEntriesRetentionDays,
    Vacuum,
    WorkspaceName,
}

/// <summary>Où ouvrir les Paramètres : un onglet et, facultativement, le contrôle à
/// focaliser, qui doit appartenir à cet onglet.</summary>
public readonly record struct SettingsTarget(SettingsTab Tab, SettingsField? Field = null);
