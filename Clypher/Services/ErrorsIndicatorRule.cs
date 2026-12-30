namespace Clypher.Services;

/// <summary>Règle pure d'allumage du point rouge sur la roue dentée : visible si une
/// erreur existe et est postérieure à la dernière consultation de l'onglet Erreurs.</summary>
public static class ErrorsIndicatorRule
{
    public static bool IsVisible(DateTime? latestErrorTimestamp, DateTime? errorsLastSeenAt)
    {
        if (latestErrorTimestamp is not { } latest)
        {
            return false;
        }

        return errorsLastSeenAt is not { } lastSeen || latest > lastSeen;
    }
}
