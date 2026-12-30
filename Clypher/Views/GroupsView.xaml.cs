using System.Windows;
using System.Windows.Controls;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class GroupsView : UserControl
{
    public GroupsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is GroupsViewModel viewModel)
        {
            await viewModel.LoadAsync();
        }
    }
}
