using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HomeCoffer.App.ViewModels;

/// <summary>Deleting one history row in a dialog: the first press asks, the second deletes.</summary>
public sealed partial class RowDeletion(Action delete, string label) : ObservableObject
{
    /// <summary>The spoken name of the first button, naming the row.</summary>
    public string Label { get; } = label;

    [ObservableProperty]
    public partial bool IsConfirming { get; private set; }

    [RelayCommand]
    private void Ask() => IsConfirming = true;

    [RelayCommand]
    private void Keep() => IsConfirming = false;

    [RelayCommand]
    private void Confirm()
    {
        if (!IsConfirming)
        {
            return;
        }

        IsConfirming = false;
        delete();
    }
}
