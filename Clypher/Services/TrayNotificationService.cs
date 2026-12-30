using Hardcodet.Wpf.TaskbarNotification;

namespace Clypher.Services;

/// <summary>Notifications shown as balloon tips of the notification area icon.</summary>
public sealed class TrayNotificationService : INotificationService
{
    private readonly TaskbarIcon _trayIcon;

    public TrayNotificationService(TaskbarIcon trayIcon) => _trayIcon = trayIcon;

    public void ShowInfo(string title, string message) =>
        _trayIcon.ShowBalloonTip(title, message, BalloonIcon.Info);

    public void ShowError(string title, string message) =>
        _trayIcon.ShowBalloonTip(title, message, BalloonIcon.Error);
}
