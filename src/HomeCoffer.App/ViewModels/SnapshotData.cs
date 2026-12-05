using HomeCoffer.Data;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>Loads what a snapshot's debt and receivable lines are computed from.</summary>
internal static class SnapshotData
{
    public static SnapshotSources Sources(BudgetStore store) => new(store.LoadLoanStates(), store.LoadCards(), store.LoadStatements(),
        store.LoadDebtStates(), store.LoadItems(), store.LoadRecords(new BudgetMonth(1, 1), new BudgetMonth(9999, 12)));
}
