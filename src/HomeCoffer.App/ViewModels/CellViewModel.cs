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

/// <summary>One grid cell. Status is shown by colour and by icon, never by colour alone.</summary>
public sealed class CellViewModel
{
    private CellViewModel(string text, CellStatus status, bool adverse, string automationName, bool belowMinimum = false)
    {
        Text = text;
        Status = status;
        IsAdverse = adverse;
        IsBelowMinimum = belowMinimum;
        AutomationName = automationName;
    }

    public string Text { get; }

    /// <summary>The figure behind <see cref="Text"/>, for the exports; null for an empty cell.</summary>
    public Money? Value { get; private init; }

    public CellStatus Status { get; }

    public bool IsPlanned => Status == CellStatus.Planned;

    public bool IsRealized => Status == CellStatus.Realized;

    public bool IsOverdue => Status == CellStatus.Overdue;

    public bool IsAdverse { get; }

    /// <summary>A card paid below its statement's minimum: the warning icon turns red.</summary>
    public bool IsBelowMinimum { get; }

    public bool IsAdverseOnly => IsAdverse && !IsBelowMinimum;

    /// <summary>What a screen reader says, e.g. "Rent, June 2026, overdue, 17,000 TRY, due 5 June 2026".</summary>
    public string AutomationName { get; }

    /// <summary>Opens the details panel (item cells only).</summary>
    public IRelayCommand? OpenCommand { get; private init; }

    /// <summary>Space key: realize a planned or overdue cell with its planned amount.</summary>
    public IRelayCommand? QuickRealizeCommand { get; private init; }

    public bool IsInteractive => OpenCommand is not null;

    /// <summary>Hover text: the trades of an asset movements month; null elsewhere.</summary>
    public string? Tip { get; private init; }

    /// <summary>A group total: drawn in semibold.</summary>
    public bool IsGroup { get; private init; }

    /// <summary>The cell takes the pointer: it opens something or has a tooltip.</summary>
    public bool IsHoverable => IsInteractive || Tip is not null;

    /// <summary>The cell only shows a tooltip: no click, so it must not look clickable.</summary>
    public bool IsTipOnly => Tip is not null && !IsInteractive;

    public static CellViewModel ForCard(Card card, BudgetMonth month, CardCell cell, PaymentTrackingViewModel screen)
    {
        var shown = cell.Actual ?? cell.Planned;
        var text = shown is { } amount ? DisplayText.Amount(amount) : "";
        var spoken = shown is { } value ? DisplayText.AmountWithCurrency(value) : "";
        var name = DisplayText.Format(Strings.Cell_Automation, card.Name, DisplayText.MonthLong(month), DisplayText.Status(cell.Status), spoken);
        if (cell.AdverseDeviation)
        {
            name += ", " + Strings.Cell_AutomationAdverse;
        }

        if (cell.BelowMinimum)
        {
            name += ", " + Strings.Cell_AutomationBelowMinimum;
        }

        var interactive = cell.Status != CellStatus.Empty || card.IsActiveIn(month);
        return new CellViewModel(text, cell.Status, cell.AdverseDeviation, name, cell.BelowMinimum)
        {
            Value = shown,
            OpenCommand = interactive ? new RelayCommand(() => screen.OpenCardDetails(card.Id, month)) : null,
            QuickRealizeCommand = interactive ? new RelayCommand(() => screen.QuickRealizeCard(card.Id, month)) : null,
        };
    }

    /// <summary>An instalment cell: an instalment can be entered in any month, so every cell opens its dialog.</summary>
    public static CellViewModel ForLoan(Loan loan, BudgetMonth month, CellView cell, PaymentTrackingViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(cell);
        var shown = cell.Actual ?? cell.Planned;
        var text = shown is { } amount ? DisplayText.Amount(amount) : "";
        var spoken = shown is { } value ? DisplayText.AmountWithCurrency(value) : "";
        var name = DisplayText.Format(Strings.Cell_Automation, loan.Name, DisplayText.MonthLong(month), DisplayText.Status(cell.Status), spoken);
        if (cell.AdverseDeviation)
        {
            name += ", " + Strings.Cell_AutomationAdverse;
        }

        return new CellViewModel(text, cell.Status, cell.AdverseDeviation, name)
        {
            Value = shown,
            OpenCommand = new RelayCommand(() => screen.OpenLoanDetails(loan.Id, month)),
            QuickRealizeCommand = new RelayCommand(() => screen.QuickRealizeLoan(loan.Id, month)),
        };
    }

    /// <summary>A movements cell: opens its dialog only when the month has a payment; Space does nothing.</summary>
    public static CellViewModel ForLoanMovement(Loan loan, BudgetMonth month, LoanMovementCell cell, PaymentTrackingViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(cell);
        var realized = cell.Status == CellStatus.Realized;
        var name = DisplayText.Format(Strings.Cell_Automation, loan.Name, DisplayText.MonthLong(month), DisplayText.Status(cell.Status),
            realized ? DisplayText.AmountWithCurrency(cell.Total) : "");
        return new CellViewModel(realized ? DisplayText.Amount(cell.Total) : "", cell.Status, adverse: false, name)
        {
            Value = realized ? cell.Total : null,
            OpenCommand = realized ? new RelayCommand(() => screen.OpenLoanMovementDetails(loan.Id, month)) : null,
        };
    }

    /// <summary>An asset movements cell: the month's net (sales − purchases); its trades in the tooltip. Opens nothing.</summary>
    public static CellViewModel ForAssetMovement(Asset asset, BudgetMonth month, AssetMovementCell cell)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(cell);
        var realized = cell.Status == CellStatus.Realized;
        var trades = cell.Trades.Select(t => AssetText.Trade(asset, t)).ToArray();
        var name = DisplayText.Format(Strings.Cell_Automation, asset.Name, DisplayText.MonthLong(month), DisplayText.Status(cell.Status),
            realized ? DisplayText.AmountWithCurrency(cell.Net) : "");
        if (trades.Length > 0)
        {
            name += ", " + string.Join("; ", trades);
        }

        return new CellViewModel(realized ? DisplayText.Amount(cell.Net) : "", cell.Status, adverse: false, name)
        {
            Value = realized ? cell.Net : null,
            Tip = trades.Length > 0 ? string.Join("\n", trades) : null,
        };
    }

    /// <summary>A payment can be entered in any month, so every debt cell opens its dialog.</summary>
    public static CellViewModel ForDebt(PersonalDebt debt, BudgetMonth month, DebtCell cell, PaymentTrackingViewModel screen)
    {
        var shown = cell.Actual ?? cell.Planned;
        var text = shown is { } amount ? DisplayText.Amount(amount) : "";
        var spoken = shown is { } value ? DisplayText.AmountWithCurrency(value) : "";
        var name = DisplayText.Format(Strings.Cell_Automation, debt.Counterparty, DisplayText.MonthLong(month), DisplayText.Status(cell.Status), spoken);
        if (cell.AdverseDeviation)
        {
            name += ", " + Strings.Cell_AutomationAdverse;
        }

        return new CellViewModel(text, cell.Status, cell.AdverseDeviation, name)
        {
            Value = shown,
            OpenCommand = new RelayCommand(() => screen.OpenDebtDetails(debt.Id, month)),
            QuickRealizeCommand = new RelayCommand(() => screen.QuickRealizeDebt(debt.Id, month)),
        };
    }

    public static CellViewModel ForItem(Item item, BudgetMonth month, CellView cell, PaymentTrackingViewModel screen)
    {
        var shown = cell.Actual ?? cell.Planned;
        var text = shown is { } amount ? DisplayText.Amount(amount) : "";
        var spoken = shown is { } value ? DisplayText.AmountWithCurrency(value) : "";
        var name = DisplayText.Format(Strings.Cell_Automation, item.Name, DisplayText.MonthLong(month), DisplayText.Status(cell.Status), spoken);
        if (cell.AdverseDeviation)
        {
            name += ", " + Strings.Cell_AutomationAdverse;
        }

        return new CellViewModel(text, cell.Status, cell.AdverseDeviation, name)
        {
            Value = shown,
            OpenCommand = new RelayCommand(() => screen.OpenDetails(item.Id, month)),
            QuickRealizeCommand = new RelayCommand(() => screen.QuickRealize(item.Id, month)),
        };
    }

    public static CellViewModel ForGroup(string groupName, BudgetMonth month, GroupCell cell)
    {
        var text = cell.Status == CellStatus.Empty ? "" : DisplayText.Amount(cell.Total);
        var name = DisplayText.Format(Strings.Cell_Automation, groupName, DisplayText.MonthLong(month), DisplayText.Status(cell.Status),
            cell.Status == CellStatus.Empty ? "" : DisplayText.AmountWithCurrency(cell.Total));
        return new CellViewModel(text, cell.Status, adverse: false, name) { IsGroup = true, Value = cell.Status == CellStatus.Empty ? null : cell.Total };
    }
}
