namespace Clypher.Models;

public sealed class AppSettings
{
    /// <summary>Nombre maximum d'entrées conservées (non épinglées).</summary>
    public int MaxHistorySize { get; set; } = 500;

    /// <summary>
    /// Noms de processus exclus de la capture (ex: "KeePass", "1Password").
    /// Comparaison insensible à la casse, sans extension (.exe).
    /// </summary>
    public List<string> ExcludedApps { get; set; } = [];

    /// <summary>Ignorer les entrées dont le contenu texte dépasse ce seuil (en caractères).</summary>
    public int MaxContentLength { get; set; } = 1_000_000;

    /// <summary>
    /// Modificateurs du raccourci global (flags Win32).
    /// MOD_CONTROL=0x0002, MOD_SHIFT=0x0004, MOD_ALT=0x0001, MOD_WIN=0x0008
    /// Défaut : Ctrl+Shift (0x0006)
    /// </summary>
    public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0004;

    /// <summary>
    /// Code de touche virtuelle Win32.
    /// Défaut : V (0x56) → Ctrl+Shift+V
    /// </summary>
    public uint HotkeyVirtualKey { get; set; } = 0x56;

    /// <summary>Dernière taille de la fenêtre de recherche rapide (null = taille par défaut).</summary>
    public double? QuickSearchWidth { get; set; }

    /// <summary>Dernière taille de la fenêtre de recherche rapide (null = taille par défaut).</summary>
    public double? QuickSearchHeight { get; set; }

    /// <summary>Dernière taille de la fenêtre des Paramètres (null = taille par défaut).</summary>
    public double? SettingsWindowWidth { get; set; }

    /// <summary>Dernière taille de la fenêtre des Paramètres (null = taille par défaut).</summary>
    public double? SettingsWindowHeight { get; set; }

    /// <summary>Dernière position de la fenêtre de recherche rapide, en DIP (null = centrée sur l'écran actif).</summary>
    public double? QuickSearchLeft { get; set; }

    /// <summary>Dernière position de la fenêtre de recherche rapide, en DIP (null = centrée sur l'écran actif).</summary>
    public double? QuickSearchTop { get; set; }

    /// <summary>Dernière position de la fenêtre des Paramètres, en DIP (null = centrée sur l'écran actif).</summary>
    public double? SettingsWindowLeft { get; set; }

    /// <summary>Dernière position de la fenêtre des Paramètres, en DIP (null = centrée sur l'écran actif).</summary>
    public double? SettingsWindowTop { get; set; }

    /// <summary>Dernière place de la fenêtre F3 sur une entrée texte sans HTML (null = taille par défaut, centrée).</summary>
    public WindowBounds? EditTextWindowBounds { get; set; }

    /// <summary>Dernière place de la fenêtre F3 sur une entrée texte portant du HTML (null = taille par défaut, centrée).</summary>
    public WindowBounds? EditHtmlWindowBounds { get; set; }

    /// <summary>Dernière place de la fenêtre F3 sur une entrée image (null = taille par défaut, centrée).</summary>
    public WindowBounds? ImagePreviewWindowBounds { get; set; }

    /// <summary>Champ de tri actuel : nom d'une valeur de <see cref="EntrySortField"/>,
    /// relu par Enum.TryParse avec repli sur "Date" si la valeur est inconnue
    /// (rétrocompatibilité de settings.json quand l'énumération s'enrichit).</summary>
    public string SortField { get; set; } = "Date";

    /// <summary>Direction du tri ("Asc" ou "Desc").</summary>
    public string SortDirection { get; set; } = "Desc";

    /// <summary>Filtre par type de contenu (null = tous, "Text", "Image", etc.).</summary>
    public string? ContentTypeFilter { get; set; } = null;

    /// <summary>Préférence de thème : "System" (suivre Windows), "Light" ou "Dark". Défaut : System.</summary>
    public string ThemePreference { get; set; } = "System";

    /// <summary>Icône du tray et des fenêtres : identifiant d'une icône de
    /// <see cref="Services.AppIconCatalog"/>. Défaut : l'icône d'origine.</summary>
    public string AppIcon { get; set; } = "ClipboardPadlock";

    /// <summary>Mode de correspondance pour la recherche par tags ("And" ou "Or"). Défaut : And.</summary>
    public string TagSearchMode { get; set; } = "And";

    /// <summary>Types de contenus capturés depuis le presse-papiers.</summary>
    public bool CaptureText { get; set; } = true;
    public bool CaptureImages { get; set; } = true;
    public bool CaptureFiles { get; set; } = true;

    /// <summary>Capturer la mise en forme HTML posée à côté du texte. Décoché, le texte
    /// reste capturé, seul.</summary>
    public bool CaptureHtml { get; set; } = true;

    /// <summary>Vrai une fois l'import de la base Ditto mené à son terme.
    /// Désactive définitivement le bouton d'import (opération à usage unique).</summary>
    public bool DittoImportDone { get; set; } = false;

    /// <summary>Affichage compact des entrées (masque la 2e ligne application/heure). Défaut : false.</summary>
    public bool CompactEntryDisplay { get; set; } = false;

    /// <summary>Afficher un aperçu de l'image au survol d'une entrée de type image
    /// (tooltip). Défaut : true.</summary>
    public bool ImageHoverPreview { get; set; } = true;

    /// <summary>Nombre de jours au-delà desquels les entrées supprimées sont
    /// purgées définitivement. 0 = purge désactivée. Défaut : 30.</summary>
    public int DeletedEntriesRetentionDays { get; set; } = 30;

    /// <summary>
    /// Respecter les formats de presse-papiers par lesquels une application signale
    /// que son contenu ne doit pas être historisé (gestionnaires de mots de passe,
    /// navigation privée...). Défaut : true (comportement sûr).
    /// </summary>
    public bool RespectClipboardExclusionFormats { get; set; } = true;

    /// <summary>
    /// Ne pas capturer les textes qui contiennent un secret reconnu (jeton d'accès, clé
    /// privée, IBAN, numéro de carte). Défaut : true.
    /// </summary>
    public bool DetectSensitiveContent { get; set; } = true;

    /// <summary>
    /// Séparateur inséré entre les entrées lors d'un collage multiple (Alt+Entrée).
    /// Stocké sous forme échappée : "\n" (saut de ligne), "\t" (tabulation),
    /// "\\" (antislash littéral). Défaut : saut de ligne.
    /// </summary>
    public string MultiPasteSeparator { get; set; } = "\\n";

    /// <summary>Horodatage de la dernière ouverture de l'onglet Erreurs (null = jamais
    /// ouvert). Pilote le point rouge sur la roue dentée.</summary>
    public DateTime? ErrorsLastSeenAt { get; set; }

    /// <summary>Commandes de la palette (Ctrl+Shift+P) exécutées le plus récemment, la
    /// plus récente en tête : noms de valeurs de PaletteCommandId, cinq au plus.</summary>
    public List<string> RecentPaletteCommands { get; set; } = [];

    /// <summary>Id du workspace actif : celui où tombent les captures et que montre la
    /// liste. Défaut : le workspace par défaut.</summary>
    public int ActiveWorkspaceId { get; set; } = Workspace.DefaultId;
}
