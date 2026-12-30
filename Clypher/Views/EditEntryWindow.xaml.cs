using System.Windows;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class EditEntryWindow : Window
{
    public EditEntryViewModel ViewModel { get; }

    public EditEntryWindow(EditEntryViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        viewModel.Saved += (_, _) => Close();
        viewModel.Cancelled += (_, _) => Close();
        Loaded += (_, _) =>
        {
            ContentTextBox.Focus();
            ContentTextBox.SelectAll();
        };
    }
}
