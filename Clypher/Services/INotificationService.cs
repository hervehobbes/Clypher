namespace Clypher.Services;

/// <summary>Shows a transient, non-blocking notification to the user.</summary>
public interface INotificationService
{
    /// <summary>Shows an informational notification.</summary>
    void ShowInfo(string title, string message);

    /// <summary>Shows an error notification.</summary>
    void ShowError(string title, string message);
}
