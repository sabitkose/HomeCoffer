using HomeCoffer.Domain.Cards;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardTests
{
    [Fact]
    public void Due_day_31_falls_on_the_last_day_of_a_short_month()
    {
        var card = NewCard(dueDay: 31);

        Assert.Equal(D(2026, 2, 28), card.DueDateIn(M(2026, 2), Calendar));
        Assert.Equal(D(2026, 3, 31), card.DueDateIn(M(2026, 3), Calendar));
    }

    [Fact]
    public void A_card_starts_in_this_month_while_its_due_date_is_still_ahead()
    {
        Assert.Equal(M(2026, 12), Card.StartMonthFor(15, D(2026, 12, 3), Calendar));
        Assert.Equal(M(2026, 12), Card.StartMonthFor(15, D(2026, 12, 15), Calendar));
        Assert.Equal(M(2027, 1), Card.StartMonthFor(15, D(2026, 12, 20), Calendar));
    }

    [Fact]
    public void A_card_is_active_from_its_start_month_through_its_closed_month()
    {
        var card = NewCard(start: M(2026, 3)) with { ClosedMonth = M(2026, 8) };

        Assert.False(card.IsActiveIn(M(2026, 2)));
        Assert.True(card.IsActiveIn(M(2026, 3)));
        Assert.True(card.IsActiveIn(M(2026, 8)));
        Assert.False(card.IsActiveIn(M(2026, 9)));
    }

    [Fact]
    public void Invalid_card_values_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new Card(CardId.New(), " ", Try, 15, TL(1), M(2026, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Card(CardId.New(), "Card", Try, 32, TL(1), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new Card(CardId.New(), "Card", Try, 15, TL(-1), M(2026, 1)));
        Assert.True(new Card(CardId.New(), "Card", Try, 15, TL(0), M(2026, 1)).EstimatedStatement.IsZero);
        Assert.Throws<ArgumentException>(() => new Card(CardId.New(), "Card", Try, 15, Dollars(10), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => NewCard() with { CreditLimit = TL(0) });
        Assert.Throws<ArgumentException>(() => NewCard() with { FutureInstallments = TL(-1) });
        Assert.Throws<ArgumentOutOfRangeException>(() => NewCard() with { ClosingDay = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => NewCard() with { InterestRate = -1m });
    }

    [Fact]
    public void A_statement_cannot_be_negative_and_its_minimum_is_not_above_it()
    {
        var card = NewCard();

        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(-1)));
        Assert.True(new Statement(card.Id, M(2026, 6), TL(0)).Amount.IsZero);
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(0), TL(1)));
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(100), TL(101)));
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(100), TL(0)));
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(100), Dollars(10)));
        Assert.Equal(TL(100), new Statement(card.Id, M(2026, 6), TL(100), TL(100)).Minimum);
    }
}
