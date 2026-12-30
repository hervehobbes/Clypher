using System.ComponentModel;
using System.Runtime.CompilerServices;
using Clypher.Services;

namespace Clypher.ViewModels;

public abstract class BaseViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected static void FireAndForget(Func<Task> operation, [CallerMemberName] string? context = null)
    {
        _ = RunSafelyAsync(operation, context);
    }

    private static async Task RunSafelyAsync(Func<Task> operation, string? context)
    {
        try
        {
            await operation();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("viewmodel", ex, context);
        }
    }
}
