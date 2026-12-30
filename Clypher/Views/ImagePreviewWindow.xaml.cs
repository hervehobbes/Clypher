using System.Windows;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class ImagePreviewWindow : Window
{
    public ImagePreviewViewModel ViewModel { get; }

    public ImagePreviewWindow(ImagePreviewViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        viewModel.Closed += (_, _) => Close();
        Loaded += async (_, _) => await viewModel.LoadAsync();
    }
}
