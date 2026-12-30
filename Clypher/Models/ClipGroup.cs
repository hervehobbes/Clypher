using System.ComponentModel;

namespace Clypher.Models;

public class ClipGroup : INotifyPropertyChanged
{
    private bool _isChecked;

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsDeletable { get; set; } = true;

    /// <summary>Entrées visibles depuis tous les workspaces (ARCHITECTURE.md, « Workspaces and sharing »).</summary>
    public bool IsShared { get; set; }

    /// <summary>Propriété UI uniquement pour la coche dans le menu contextuel. Non persistée en base.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked != value)
            {
                _isChecked = value;
                OnPropertyChanged(nameof(IsChecked));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
