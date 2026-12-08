using HomeCoffer.Domain.Overview;
using static HomeCoffer.Domain.Tests.Overview.OverviewFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Overview;

public sealed class DebtSummaryTests
{
    [Fact]
    public void Each_currency_has_its_total_this_month_earlier_overdue_and_receivable()
    {
        var summary = DebtSummary.Of(Sources(), Today, Calendar);

        var lira = summary.Single(s => s.Currency == Try);
        // Loan principal 280,000 + card 9,000 + personal debt 12,000 + overdue rent and electricity 18,800, plus this
        // month's internet 450 and market potential 3,650 (the instalment is inside the principal).
        Assert.Equal(TL(323900), lira.Total);
        // Rent, electricity, internet, market, card, instalment and the debt payment of June.
        Assert.Equal(TL(61000), lira.ThisMonth);
        Assert.Equal(TL(900), lira.OverdueEarlier);
        Assert.Equal(TL(2500), lira.Receivable);

        var dollar = summary.Single(s => s.Currency == Usd);
        Assert.Equal((Dollars(15), Dollars(15), Dollars(0), Dollars(0)), (dollar.Total, dollar.ThisMonth, dollar.OverdueEarlier, dollar.Receivable));
    }

    [Fact]
    public void Nothing_owed_gives_no_currency()
    {
        Assert.Empty(DebtSummary.Of(HomeCoffer.Domain.Snapshots.SnapshotSources.None, Today, Calendar));
    }
}
