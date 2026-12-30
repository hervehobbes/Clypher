namespace Clypher.Services;

/// <summary>Inscription de Clypher au démarrage de Windows (clé Run de l'utilisateur
/// courant). Le registre fait seul foi : aucune copie de cet état dans settings.json.</summary>
public interface IWindowsStartup
{
    /// <summary>Vrai si une valeur d'inscription au démarrage existe pour Clypher.</summary>
    bool IsEnabled();

    /// <summary>Inscrit (<paramref name="enabled"/> vrai) ou retire Clypher du démarrage
    /// de Windows. En cas d'échec d'accès au registre, journalise et laisse l'état
    /// inchangé.</summary>
    void SetEnabled(bool enabled);
}
