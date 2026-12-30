using Clypher.Resources;

namespace Clypher.Services;

/// <summary>Entrée du sélecteur d'icône de Paramètres → Général.</summary>
/// <param name="Id">Identifiant persisté dans <c>AppSettings.AppIcon</c>.</param>
/// <param name="Libelle">Libellé affiché, dans la culture de l'interface.</param>
/// <param name="Apercu">URI pack de l'aperçu 64 px.</param>
public sealed record OptionIcone(string Id, string Libelle, Uri Apercu);

/// <summary>Les icônes proposées et leurs ressources (<c>Assets/*.ico</c>, <c>Assets/*-64.png</c>).</summary>
public static class AppIconCatalog
{
    /// <summary>L'icône d'origine, qui est aussi celle de l'exécutable.</summary>
    public const string DefaultId = "ClipboardPadlock";

    private static readonly (string Id, string Fichier, Func<string> Libelle)[] Icones =
    [
        ("PadlockBadge", "clypher-padlock-badge", () => Strings.Settings_AppIcon_PadlockBadge),
        ("Keyhole", "clypher-keyhole", () => Strings.Settings_AppIcon_Keyhole),
        (DefaultId, "clypher", () => Strings.Settings_AppIcon_ClipboardPadlock),
        ("EncryptedText", "clypher-encrypted-text", () => Strings.Settings_AppIcon_EncryptedText),
    ];

    /// <summary>Entrées du sélecteur. Propriété calculée, comme <c>ThemePalette.Options</c> :
    /// figée au chargement du type, elle garderait les libellés de la mauvaise culture.</summary>
    public static IReadOnlyList<OptionIcone> Options =>
        [.. Icones.Select(i => new OptionIcone(i.Id, i.Libelle(), PackUri(i.Fichier + "-64.png")))];

    /// <summary>Vrai si <paramref name="id"/> désigne une icône du catalogue.</summary>
    public static bool EstUneOption(string? id) => Icones.Any(i => i.Id == id);

    /// <summary>URI pack du .ico de <paramref name="id"/> ; celui de l'icône d'origine si
    /// l'identifiant est inconnu.</summary>
    public static Uri IcoUri(string? id)
    {
        var connu = EstUneOption(id) ? id : DefaultId;
        return PackUri(Icones.First(i => i.Id == connu).Fichier + ".ico");
    }

#pragma warning disable S1075 // URI pack:// de ressource embarquée, pas un chemin disque
    private static Uri PackUri(string fichier) => new($"pack://application:,,,/Assets/{fichier}");
#pragma warning restore S1075
}
