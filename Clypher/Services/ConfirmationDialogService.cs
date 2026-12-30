using System.Linq;
using System.Windows;
using Clypher.Resources;
using Clypher.Views;

namespace Clypher.Services;

public sealed class ConfirmationDialogService : IConfirmationDialogService
{
    public bool Confirm(string message, string title)
        => Confirm(message, title, Strings.ConfirmDialog_Btn_Delete);

    public bool Confirm(string message, string title, string confirmLabel)
    {
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);

        var dialog = new ConfirmationDialog(message, title, confirmLabel);
        if (owner is not null)
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true;
    }
}
