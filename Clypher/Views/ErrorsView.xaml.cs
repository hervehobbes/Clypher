using System.Windows;
using System.Windows.Controls;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class ErrorsView : UserControl
{
    public ErrorsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ErrorsViewModel viewModel)
        {
            await viewModel.LoadAsync();
        }
    }
}
