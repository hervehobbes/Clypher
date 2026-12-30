using System.Windows;
using System.Windows.Controls;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class TagsManagementView : UserControl
{
    public TagsManagementView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is TagsManagementViewModel viewModel)
        {
            await viewModel.LoadAsync();
        }
    }
}
