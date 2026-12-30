using System.Windows;

namespace Clypher.Views;

public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog(string message, string title, string confirmLabel)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmLabel;
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => DialogResult = true;
    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
