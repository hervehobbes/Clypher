namespace Clypher.Services;

/// <summary>Réponse à « Enregistrer les modifications ? ».</summary>
public enum UnsavedChangesChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>Demande quoi faire de réglages en attente au moment de fermer une fenêtre.</summary>
public interface IUnsavedChangesPrompt
{
    /// <summary>Affiche la question et rend le choix de l'utilisateur.</summary>
    UnsavedChangesChoice Ask();
}
