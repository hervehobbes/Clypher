namespace Clypher.Models;

/// <summary>Couleurs proposées pour un workspace : accents Fluent, lisibles sous un texte blanc sur tous les thèmes.</summary>
public static class WorkspaceColors
{
    /// <summary>Les 8 couleurs, au format #RRGGBB.</summary>
    public static readonly IReadOnlyList<string> Palette =
        ["#D13438", "#CA5010", "#986F0B", "#107C10", "#038387", "#0063B1", "#8764B8", "#C239B3"];

    /// <summary>Une couleur de la palette tirée avec <paramref name="random"/>.</summary>
#pragma warning disable CA5394 // Choix d'une couleur d'accent décorative : aucun enjeu de sécurité, et Random reste injectable pour les tests
    public static string PickRandom(Random random) => Palette[random.Next(Palette.Count)];
#pragma warning restore CA5394
}
