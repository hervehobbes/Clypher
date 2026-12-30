using System.Windows;
using System.Windows.Controls;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class WorkspacesView : UserControl
{
    public WorkspacesView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is WorkspacesViewModel viewModel)
        {
            await viewModel.LoadAsync();
        }
    }
}
