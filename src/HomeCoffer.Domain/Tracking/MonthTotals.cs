using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

/// <summary>
/// Income, expense and difference of one budget month, separately per currency (never converted).
/// Planned entries count; potential amounts count while the month runs and are reported separately too.
/// </summary>
public sealed class MonthTotals
{
    private readonly Dictionary<Currency, CurrencyTotals> _byCurrency;

    private MonthTotals(Dictionary<Currency, CurrencyTotals> byCurrency, IReadOnlyList<Currency> currencies)
    {
        _byCurrency = byCurrency;
        Currencies = currencies;
    }

    /// <summary>Currencies with at least one non-empty cell, in order of first appearance.</summary>
    public IReadOnlyList<Currency> Currencies { get; }

    public CurrencyTotals For(Currency currency) =>
        _byCurrency.TryGetValue(currency, out var totals) ? totals : CurrencyTotals.Zero(currency);

    public static MonthTotals From(IEnumerable<CellView> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var byCurrency = new Dictionary<Currency, CurrencyTotals>();
        var order = new List<Currency>();
        foreach (var cell in cells.Where(c => c.Status != CellStatus.Empty))
        {
            if (!byCurrency.TryGetValue(cell.Currency, out var totals))
            {
                totals = CurrencyTotals.Zero(cell.Currency);
                order.Add(cell.Currency);
            }

            byCurrency[cell.Currency] = totals.Add(cell);
        }

        return new MonthTotals(byCurrency, order);
    }
}

/// <summary>Totals of one currency. "Without potential" is the figure as of today, shown small under the main one.</summary>
public sealed record CurrencyTotals(
    Currency Currency,
    Money IncomeWithoutPotential,
    Money PotentialIncome,
    Money ExpenseWithoutPotential,
    Money PotentialExpense)
{
    public Money Income => IncomeWithoutPotential + PotentialIncome;

    public Money Expense => ExpenseWithoutPotential + PotentialExpense;

    public Money Difference => Income - Expense;

    public Money DifferenceWithoutPotential => IncomeWithoutPotential - ExpenseWithoutPotential;

    public bool IncludesPotential => !PotentialIncome.IsZero || !PotentialExpense.IsZero;

    public static CurrencyTotals Zero(Currency currency)
    {
        var zero = Money.Zero(currency);
        return new CurrencyTotals(currency, zero, zero, zero, zero);
    }

    internal CurrencyTotals Add(CellView cell) => cell.Kind == ItemKind.Income
        ? this with { IncomeWithoutPotential = IncomeWithoutPotential + cell.Effective, PotentialIncome = PotentialIncome + cell.Potential }
        : this with { ExpenseWithoutPotential = ExpenseWithoutPotential + cell.Effective, PotentialExpense = PotentialExpense + cell.Potential };
}
