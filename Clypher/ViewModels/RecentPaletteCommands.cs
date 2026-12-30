namespace Clypher.ViewModels;

/// <summary>Commandes récentes de la palette, lues et écrites dans settings.json sous
/// forme de noms de valeurs de <see cref="PaletteCommandId"/>.</summary>
public static class RecentPaletteCommands
{
    /// <summary>Nombre de commandes retenues.</summary>
    public const int Capacity = 5;

    /// <summary>Identifiants enregistrés, dans l'ordre. Un nom qui ne désigne plus
    /// aucune commande (retirée depuis, ou fichier modifié à la main) est ignoré.</summary>
    public static IReadOnlyList<PaletteCommandId> Parse(IEnumerable<string> names) =>
        names
            .Select(n => Enum.TryParse<PaletteCommandId>(n, out var id) && Enum.IsDefined(id) ? id : (PaletteCommandId?)null)
            .OfType<PaletteCommandId>()
            .ToList();

    /// <summary>Liste à enregistrer après l'exécution de <paramref name="executed"/> :
    /// il passe en tête, sans doublon, et la liste est tronquée à <see cref="Capacity"/>.</summary>
    public static List<string> Record(IEnumerable<string> names, PaletteCommandId executed)
    {
        var name = executed.ToString();
        return [name, .. names.Where(n => n != name).Take(Capacity - 1)];
    }
}
