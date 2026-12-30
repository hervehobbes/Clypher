using System.Windows;
using System.Windows.Input;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class TagsWindow : Window
{
    public TagsViewModel ViewModel { get; }

    public TagsWindow(TagsViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        NewTagBox.Focus();
        await ViewModel.LoadAsync();
    }

    private void OnNewTagPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel.IsSuggestionsOpen)
        {
            switch (e.Key)
            {
                case Key.Down:
                    ViewModel.MoveSuggestionSelection(+1);
                    e.Handled = true;
                    return;
                case Key.Up:
                    ViewModel.MoveSuggestionSelection(-1);
                    e.Handled = true;
                    return;
                case Key.Tab:
                case Key.Enter:
                    AcceptCurrentSuggestion();
                    e.Handled = true;
                    return;
                case Key.Escape:
                    ViewModel.CloseSuggestions();
                    e.Handled = true;
                    return;
            }
        }
        else if (e.Key == Key.Enter)
        {
            ViewModel.AddTagCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void AcceptCurrentSuggestion()
    {
        if (ViewModel.SelectedSuggestionIndex < 0 ||
            ViewModel.SelectedSuggestionIndex >= ViewModel.Suggestions.Count) return;

        var tag = ViewModel.Suggestions[ViewModel.SelectedSuggestionIndex];
        ViewModel.AcceptSuggestion(tag);
        ViewModel.AddTagCommand.Execute(null);
        NewTagBox.Focus();
    }

    private void OnSuggestionClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<System.Windows.Controls.ListBoxItem>(source) is { DataContext: string tag })
        {
            ViewModel.AcceptSuggestion(tag);
            ViewModel.AddTagCommand.Execute(null);
            NewTagBox.Focus();
            e.Handled = true;
        }
    }

    private static T? FindAncestor<T>(DependencyObject source) where T : DependencyObject
    {
        var current = source;
        while (current is not null)
        {
            if (current is T match) return match;
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
