using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>Rename or delete a group of the payment tracking grid.</summary>
public sealed partial class GroupEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly PaymentTrackingViewModel _screen;
    private readonly GroupId _id;

    public GroupEditorViewModel(BudgetStore store, PaymentTrackingViewModel screen, GroupId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _id = id;
        Name = store.LoadGroups().Single(g => g.Id == id).Name;
    }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string? NameError { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            NameError = Strings.CardEditor_Required;
            return;
        }

        try
        {
            _store.RenameGroup(_id, Name);
        }
        catch (InvalidOperationException)
        {
            NameError = Strings.Editor_GroupNameTaken;
            return;
        }

        _screen.CloseDetails();
    }

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void Keep() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (ConfirmingDelete)
        {
            _store.DeleteGroup(_id);
            _screen.CloseDetails();
        }
    }
}
