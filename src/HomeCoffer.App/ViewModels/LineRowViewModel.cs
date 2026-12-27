using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>Where a stored item or group line sits; lines of one level can be reordered among themselves.</summary>
public sealed record RowOrder(Guid Id, bool IsGroup, ItemKind Kind, GroupId? Parent)
{
    public bool CanMoveNextTo(RowOrder other) =>
        other is not null && Id != other.Id && IsGroup == other.IsGroup && Kind == other.Kind && Parent == other.Parent;
}

/// <summary>An item or group line of the grid.</summary>
public sealed class LineRowViewModel
{
    private LineRowViewModel(string label, string subtitle, int depth, IReadOnlyList<CellViewModel> cells, Money annual)
    {
        Label = label;
        Subtitle = subtitle;
        Depth = depth;
        Cells = cells;
        Annual = annual;
    }

    public string Label { get; }

    public string Subtitle { get; }

    public int Depth { get; }

    /// <summary>Left padding of the label: nesting depth plus room for the group toggle.</summary>
    public Avalonia.Thickness LabelPadding => new(12 + (Depth * 20), 0, 8, 0);

    public bool IsGroup { get; private init; }

    public bool IsExpanded { get; private init; }

    public string ToggleLabel { get; private init; } = "";

    public IRelayCommand? ToggleCommand { get; private init; }

    /// <summary>A group line with an expand / collapse button (stored groups; the automatic Loans heading has none).</summary>
    public bool HasToggle => IsGroup && ToggleCommand is not null;

    public bool IsItem => !IsGroup;

    /// <summary>A group heading with nothing to open (the debt groups): text instead of a button.</summary>
    public bool IsPlainHeading => IsGroup && EditCommand is null;

    /// <summary>Opens the item dialog; null on group lines.</summary>
    public IRelayCommand? EditCommand { get; private init; }

    public string EditLabel { get; private init; } = "";

    /// <summary>Set on stored items and groups; the lines coming from other screens keep their order.</summary>
    public RowOrder? Order { get; private init; }

    public string? ReorderHint => Order is null ? null : Strings.Row_ReorderHint;

    public string EditTip => Order is null ? EditLabel : EditLabel + Environment.NewLine + Strings.Row_ReorderHint;

    public bool IsCollapsed => IsGroup && !IsExpanded;

    public IReadOnlyList<CellViewModel> Cells { get; }

    public Money Annual { get; }

    public string AnnualText => DisplayText.Amount(Annual);

    /// <summary>The automatic "Loans" heading of one currency: a group line without a toggle.</summary>
    public static LineRowViewModel ForLoanHeading(LoanHeading heading, bool showCurrency, IReadOnlyList<BudgetMonth> months)
    {
        ArgumentNullException.ThrowIfNull(heading);
        var label = showCurrency ? DisplayText.Format(Strings.Section_LoansIn, heading.Currency.Code) : Strings.Section_Loans;
        var cells = heading.Cells.Select((cell, i) => CellViewModel.ForGroup(label, months[i], cell)).ToArray();
        return new LineRowViewModel(label, heading.Currency.Code, 0, cells, heading.AnnualTotal)
        {
            IsGroup = true,
            IsExpanded = true,
        };
    }

    public static LineRowViewModel ForLoan(LoanRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(row);
        var loan = row.Loan;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForLoan(loan, months[i], cell, screen)).ToArray();
        return new LineRowViewModel(loan.Name, PrincipalSubtitle(row.State), 1, cells, row.AnnualTotal)
        {
            EditCommand = new RelayCommand(screen.ShowDebts),
            EditLabel = DisplayText.Format(Strings.Row_OpenLoan, loan.Name),
        };
    }

    public static LineRowViewModel ForLoanMovement(LoanMovementRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(row);
        var loan = row.Loan;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForLoanMovement(loan, months[i], cell, screen)).ToArray();
        return new LineRowViewModel(loan.Name, PrincipalSubtitle(row.State), 1, cells, row.AnnualTotal)
        {
            EditCommand = new RelayCommand(screen.ShowDebts),
            EditLabel = DisplayText.Format(Strings.Row_OpenLoan, loan.Name),
        };
    }

    /// <summary>A read-only asset movements row; its header switches to the Assets screen.</summary>
    public static LineRowViewModel ForAssetMovement(AssetMovementRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(row);
        var asset = row.Asset;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForAssetMovement(asset, months[i], cell)).ToArray();
        return new LineRowViewModel(asset.Name, $"{AssetText.Kind(asset.Kind)} · {asset.CostCurrency.Code}", 1, cells,
            row.AnnualTotal)
        {
            EditCommand = new RelayCommand(screen.ShowAssets),
            EditLabel = DisplayText.Format(Strings.Row_OpenAsset, asset.Name),
        };
    }

    private static string PrincipalSubtitle(LoanState state) =>
        DisplayText.Format(Strings.Loan_RowSubtitle, DisplayText.AmountWithCurrency(state.LatestPrincipal.Amount));

    public static LineRowViewModel ForItem(ItemRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        var item = row.Item;
        var schedule = DisplayText.Frequency(item.Schedule.Frequency);
        if (item.Schedule.DueDayOfMonth is { } day)
        {
            schedule += " · " + DisplayText.Format(Strings.Due_DayOfMonth, day);
        }

        var cells = row.Cells.Select((cell, i) => CellViewModel.ForItem(item, months[i], cell, screen)).ToArray();
        return new LineRowViewModel(item.Name, $"{schedule} · {item.Currency.Code}", row.Depth, cells, row.AnnualTotal)
        {
            Order = new RowOrder(item.Id.Value, IsGroup: false, item.Kind, item.Group),
            EditCommand = new RelayCommand(() => screen.EditItem(item.Id)),
            EditLabel = DisplayText.Format(Strings.Row_Edit, item.Name),
        };
    }

    public static LineRowViewModel ForCard(CardRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        var card = row.Card;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForCard(card, months[i], cell, screen)).ToArray();
        return new LineRowViewModel(card.Name, DisplayText.Format(Strings.Card_Subtitle, card.DueDay, card.Currency.Code), 0, cells,
            row.AnnualTotal)
        {
            EditCommand = new RelayCommand(screen.ShowDebts),
            EditLabel = DisplayText.Format(Strings.Row_OpenDebts, card.Name),
        };
    }

    public static LineRowViewModel ForDebt(DebtRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        var debt = row.Debt;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForDebt(debt, months[i], cell, screen)).ToArray();
        var subtitle = DisplayText.Format(Strings.Debt_RowSubtitle, DisplayText.AmountWithCurrency(row.State.Left));
        return new LineRowViewModel(debt.Counterparty, subtitle, 1, cells, row.AnnualTotal)
        {
            EditCommand = new RelayCommand(screen.ShowDebts),
            EditLabel = DisplayText.Format(Strings.Row_OpenDebtRecord, debt.Counterparty),
        };
    }

    public static LineRowViewModel ForGroup(GroupRow row, bool expanded, IReadOnlyList<BudgetMonth> months, Action<GroupId> toggle, Action<GroupId> edit)
    {
        var group = row.Group;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForGroup(group.Name, months[i], cell)).ToArray();
        return new LineRowViewModel(group.Name, DisplayText.Format(Strings.Group_Subtitle, group.Currency.Code), row.Depth, cells, row.AnnualTotal)
        {
            IsGroup = true,
            IsExpanded = expanded,
            Order = new RowOrder(group.Id.Value, IsGroup: true, group.Kind, group.Parent),
            ToggleLabel = DisplayText.Format(expanded ? Strings.Group_Collapse : Strings.Group_Expand, group.Name),
            ToggleCommand = new RelayCommand(() => toggle(group.Id)),
            EditCommand = new RelayCommand(() => edit(group.Id)),
            EditLabel = DisplayText.Format(Strings.Row_Edit, group.Name),
        };
    }
}
