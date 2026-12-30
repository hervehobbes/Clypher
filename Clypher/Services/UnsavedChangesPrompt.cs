using System.Windows;
using Clypher.Resources;

namespace Clypher.Services;

/// <summary>Question Oui / Non / Annuler par la MessageBox Windows (libellés des boutons dans la
/// langue du système).</summary>
public sealed class UnsavedChangesPrompt : IUnsavedChangesPrompt
{
    public UnsavedChangesChoice Ask() =>
        MessageBox.Show(
            Strings.Settings_Confirm_UnsavedChanges,
            Strings.Settings_Confirm_UnsavedChanges_Title,
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel) switch
        {
            MessageBoxResult.Yes => UnsavedChangesChoice.Save,
            MessageBoxResult.No => UnsavedChangesChoice.Discard,
            _ => UnsavedChangesChoice.Cancel,
        };
}
