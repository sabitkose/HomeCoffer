using HomeCoffer.Domain.Cards;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardDraftTests
{
    private static readonly CardDraft Valid = CardDraft.New(Try) with
    {
        Name = " Everyday card ", DueDay = 15, EstimatedStatement = 12000m, Statement = 14500m, Minimum = 4350m,
    };

    [Fact]
    public void A_complete_new_card_has_no_errors_and_builds_a_trimmed_card()
    {
        Assert.Empty(Valid.Validate());

        var card = Valid.ToCard(CardId.New(), M(2026, 12));

        Assert.Equal("Everyday card", card.Name);
        Assert.Equal(15, card.DueDay);
        Assert.Equal(TL(12000), card.EstimatedStatement);
        Assert.Equal(M(2026, 12), card.StartMonth);
    }

    [Fact]
    public void A_blank_new_card_reports_every_required_field()
    {
        var errors = CardDraft.New(Try).Validate();

        Assert.Contains(new CardDraftError(CardField.Name, CardProblem.Required), errors);
        Assert.Contains(new CardDraftError(CardField.DueDay, CardProblem.Required), errors);
        Assert.Contains(new CardDraftError(CardField.EstimatedStatement, CardProblem.Required), errors);
        Assert.Contains(new CardDraftError(CardField.Statement, CardProblem.Required), errors);
    }

    [Fact]
    public void An_existing_card_does_not_ask_for_the_statement()
    {
        var draft = CardDraft.FromCard(NewCard());

        Assert.False(draft.IsNew);
        Assert.Empty(draft.Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void Days_outside_1_to_31_are_refused(int day)
    {
        Assert.Contains(new CardDraftError(CardField.DueDay, CardProblem.OutOfRange), (Valid with { DueDay = day }).Validate());
        Assert.Contains(new CardDraftError(CardField.ClosingDay, CardProblem.OutOfRange), (Valid with { ClosingDay = day }).Validate());
    }

    [Fact]
    public void Amount_rules()
    {
        Assert.Contains(new CardDraftError(CardField.EstimatedStatement, CardProblem.Negative), (Valid with { EstimatedStatement = -1m }).Validate());
        Assert.Contains(new CardDraftError(CardField.Statement, CardProblem.Negative), (Valid with { Statement = -1m }).Validate());
        Assert.Empty((Valid with { EstimatedStatement = 0m, Statement = 0m, Minimum = null }).Validate());
        Assert.Contains(new CardDraftError(CardField.Minimum, CardProblem.AboveStatement), (Valid with { Statement = 0m, Minimum = 100m }).Validate());
        Assert.Contains(new CardDraftError(CardField.Minimum, CardProblem.AboveStatement), (Valid with { Minimum = 15000m }).Validate());
        Assert.Contains(new CardDraftError(CardField.Minimum, CardProblem.MustBePositive), (Valid with { Minimum = 0m }).Validate());
        Assert.Contains(new CardDraftError(CardField.CreditLimit, CardProblem.MustBePositive), (Valid with { CreditLimit = 0m }).Validate());
        Assert.Contains(new CardDraftError(CardField.FutureInstallments, CardProblem.Negative), (Valid with { FutureInstallments = -1m }).Validate());
        Assert.Contains(new CardDraftError(CardField.InterestRate, CardProblem.Negative), (Valid with { InterestRate = -0.5m }).Validate());
        Assert.Empty((Valid with { FutureInstallments = 0m, InterestRate = 0m }).Validate());
    }

    [Fact]
    public void Optional_fields_reach_the_card_and_come_back()
    {
        var draft = Valid with
        {
            ClosingDay = 5, CreditLimit = 100000m, FutureInstallments = 20000m, InterestRate = 4.25m, InterestPeriod = InterestPeriod.Yearly,
        };

        var back = CardDraft.FromCard(draft.ToCard(CardId.New(), M(2026, 12)));

        Assert.Equal((5, 100000m, 20000m, 4.25m, InterestPeriod.Yearly),
            (back.ClosingDay!.Value, back.CreditLimit!.Value, back.FutureInstallments!.Value, back.InterestRate!.Value, back.InterestPeriod));
    }
}
