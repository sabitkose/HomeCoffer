using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>One currency of the debt summary (Debts screen and Dashboard); the last two lines are null when zero.</summary>
public sealed class DebtTotalsViewModel(DebtTotals totals)
{
    public string Currency { get; } = totals.Currency.Code;

    public string TotalText { get; } = DisplayText.AmountWithCurrency(totals.Total);

    public string ThisMonthText { get; } = DisplayText.AmountWithCurrency(totals.ThisMonth);

    public string? OverdueEarlierText { get; } = totals.OverdueEarlier.IsZero ? null : DisplayText.AmountWithCurrency(totals.OverdueEarlier);

    public string? ReceivableText { get; } = totals.Receivable.IsZero ? null : DisplayText.AmountWithCurrency(totals.Receivable);
}

/// <summary>This month's income, expense and difference of one currency, potential included, with today's difference.</summary>
public sealed class MonthTotalsRowViewModel(CurrencyTotals totals)
{
    public string Currency { get; } = totals.Currency.Code;

    public string IncomeText { get; } = DisplayText.AmountWithCurrency(totals.Income);

    public string ExpenseText { get; } = DisplayText.AmountWithCurrency(totals.Expense);

    public string DifferenceText { get; } = DisplayText.AmountWithCurrency(totals.Difference);

    public bool IsNegative { get; } = totals.Difference.Amount < 0;

    /// <summary>"now 12,400 TRY"; null without potential amounts.</summary>
    public string? NowText { get; } = totals.IncludesPotential
        ? DisplayText.Format(Strings.Total_Now, DisplayText.AmountWithCurrency(totals.DifferenceWithoutPotential))
        : null;
}

/// <summary>A payment due soon: name, due date and amount.</summary>
public sealed class UpcomingRowViewModel(Payable payable)
{
    public string Name { get; } = payable.Name;

    public string DueText { get; } = payable.DueDate is { } due ? DisplayText.Date(due) : "";

    public string AmountText { get; } = DisplayText.AmountWithCurrency(payable.Amount);
}

/// <summary>Amounts of several currencies on one line: "18,800 TRY · 15 USD".</summary>
internal static class CurrencyAmounts
{
    public static string Text(IEnumerable<Money> amounts) => string.Join(" · ", amounts
        .GroupBy(a => a.Currency)
        .Select(g => DisplayText.AmountWithCurrency(Money.Sum(g, g.Key))));
}
