namespace Clypher.Services;

public interface IConfirmationDialogService
{
    bool Confirm(string message, string title);

    /// <summary>Comme <see cref="Confirm(string, string)"/>, avec <paramref name="confirmLabel"/> sur le
    /// bouton de confirmation. Rend true si l'utilisateur confirme.</summary>
    bool Confirm(string message, string title, string confirmLabel);
}
