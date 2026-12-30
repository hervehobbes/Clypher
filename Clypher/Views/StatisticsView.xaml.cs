using System.Windows;
using System.Windows.Controls;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class StatisticsView : UserControl
{
    public StatisticsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is StatisticsViewModel viewModel)
        {
            await viewModel.LoadAsync();
        }
    }
}
