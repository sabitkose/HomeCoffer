using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public class MonthTotalsTests
{
    [Fact]
    public void Totals_include_planned_entries_and_potential_amounts_per_currency()
    {
        var salary = Monthly("Salary", ItemKind.Income, TL(50000));
        var rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
        var market = Monthly("Market", ItemKind.Expense, TL(6000));
        var netflix = Monthly("Netflix", ItemKind.Expense, Dollars(15));
        var june = M(2026, 6);
        var today = D(2026, 6, 15);

        var cells = new[]
        {
            Evaluate(salary, june, CellRecord.Realized(salary, june, TL(50000), D(2026, 6, 1), Calendar), today),
            Evaluate(rent, june, CellRecord.Realized(rent, june, TL(15000), D(2026, 6, 5), Calendar), today),
            Evaluate(market, june, CellRecord.WithSubEntry(market, june, new SubEntry(TL(2350), D(2026, 6, 3)), Calendar), today),
            Evaluate(netflix, june, null, today),
        };

        var totals = MonthTotals.From(cells);

        var tl = totals.For(Try);
        Assert.Equal(TL(50000), tl.Income);
        Assert.Equal(TL(21000), tl.Expense);          // 15,000 + 2,350 + 3,650 potential
        Assert.Equal(TL(29000), tl.Difference);
        Assert.Equal(TL(17350), tl.ExpenseWithoutPotential);
        Assert.Equal(TL(32650), tl.DifferenceWithoutPotential);
        Assert.True(tl.IncludesPotential);

        var usd = totals.For(Usd);
        Assert.Equal(Dollars(0), usd.Income);
        Assert.Equal(Dollars(15), usd.Expense);
        Assert.Equal(Dollars(-15), usd.Difference);
        Assert.False(usd.IncludesPotential);

        Assert.Equal([Try, Usd], totals.Currencies);
    }

    [Fact]
    public void Empty_month_has_no_currency_rows()
    {
        Assert.Empty(MonthTotals.From([]).Currencies);
    }
}
