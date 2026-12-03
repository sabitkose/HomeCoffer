using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>The Debts screen. For now only its CREDIT CARDS section: one box per open card.</summary>
public sealed partial class DebtsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;

    public DebtsViewModel(BudgetStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Refresh();
    }

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    internal BudgetMonth CurrentMonth => _store.Calendar.MonthOf(Today);

    public string TodayText => DisplayText.Format(Strings.PaymentTracking_Today, DisplayText.LongDate(Today));

    public ObservableCollection<CardBoxViewModel> Cards { get; } = [];

    [ObservableProperty]
    public partial bool HasNoCards { get; private set; }

    [ObservableProperty]
    public partial CardEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial StatementEditorViewModel? StatementEditor { get; set; }

    public bool IsDialogOpen => Editor is not null || StatementEditor is not null;

    partial void OnEditorChanged(CardEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnStatementEditorChanged(StatementEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    internal void UpdateStatement(CardId card) => StatementEditor = new StatementEditorViewModel(_store, this, card);

    internal void CloseStatementEditor() => StatementEditor = null;

    internal void StatementSaved()
    {
        StatementEditor = null;
        Refresh();
    }

    internal void Refresh()
    {
        Cards.Clear();
        foreach (var card in _store.LoadCards().Where(c => !c.IsClosed))
        {
            Cards.Add(new CardBoxViewModel(_store, card, this));
        }

        HasNoCards = Cards.Count == 0;
    }

    [RelayCommand]
    private void AddCard() => Editor = CardEditorViewModel.ForNew(_store, this);

    internal void EditCard(CardId card) => Editor = CardEditorViewModel.ForExisting(_store, this, card);

    internal void CloseEditor() => Editor = null;

    /// <summary>After a save, close or delete: close the dialog and redraw.</summary>
    internal void CardsChanged()
    {
        Editor = null;
        Refresh();
    }
}
