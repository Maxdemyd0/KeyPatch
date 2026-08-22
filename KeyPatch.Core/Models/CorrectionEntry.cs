using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace KeyPatch.Core.Models;

public class CorrectionEntry : INotifyPropertyChanged
{
    private string _typed = string.Empty;
    private string _replacement = string.Empty;
    private bool _isEnabled = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Typed
    {
        get => _typed;
        set => SetField(ref _typed, value);
    }

    public string Replacement
    {
        get => _replacement;
        set => SetField(ref _replacement, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetField(ref _isEnabled, value);
    }

    private void SetField<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }
}
