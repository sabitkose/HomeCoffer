using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Cards;

public enum CardField
{
    Name,
    DueDay,
    EstimatedStatement,
    Statement,
    Minimum,
    ClosingDay,
    CreditLimit,
    FutureInstallments,
    InterestRate,
}

public enum CardProblem
{
    Required,
    MustBePositive,
    Negative,
    OutOfRange,
    AboveStatement,
}

public readonly record struct CardDraftError(CardField Field, CardProblem Problem);

/// <summary>
/// The values of the card dialog as entered. A new card also asks for its current statement (and optional minimum),
/// which becomes the statement of its first month.
/// </summary>
public sealed record CardDraft
{
    public string Name { get; init; } = "";

    public Currency Currency { get; init; }

    public int? DueDay { get; init; }

    public decimal? EstimatedStatement { get; init; }

    /// <summary>The current statement; asked for only when <see cref="IsNew"/>.</summary>
    public decimal? Statement { get; init; }

    public decimal? Minimum { get; init; }

    public int? ClosingDay { get; init; }

    public decimal? CreditLimit { get; init; }

    public decimal? FutureInstallments { get; init; }

    public decimal? InterestRate { get; init; }

    public InterestPeriod InterestPeriod { get; init; }

    public bool IsNew { get; init; }

    public static CardDraft New(Currency currency) => new() { Currency = currency, IsNew = true };

    public static CardDraft FromCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new CardDraft
        {
            Name = card.Name,
            Currency = card.Currency,
            DueDay = card.DueDay,
            EstimatedStatement = card.EstimatedStatement.Amount,
            ClosingDay = card.ClosingDay,
            CreditLimit = card.CreditLimit?.Amount,
            FutureInstallments = card.FutureInstallments?.Amount,
            InterestRate = card.InterestRate,
            InterestPeriod = card.InterestPeriod,
        };
    }

    public IReadOnlyList<CardDraftError> Validate()
    {
        var errors = new List<CardDraftError>();
        if (string.IsNullOrWhiteSpace(Name))
        {
            errors.Add(new(CardField.Name, CardProblem.Required));
        }

        Day(errors, CardField.DueDay, DueDay, required: true);
        NotNegative(errors, CardField.EstimatedStatement, EstimatedStatement);
        if (IsNew)
        {
            errors.AddRange(ValidateStatement(Statement, Minimum));
        }

        Day(errors, CardField.ClosingDay, ClosingDay, required: false);
        Positive(errors, CardField.CreditLimit, CreditLimit, required: false);
        if (FutureInstallments < 0)
        {
            errors.Add(new(CardField.FutureInstallments, CardProblem.Negative));
        }

        if (InterestRate < 0)
        {
            errors.Add(new(CardField.InterestRate, CardProblem.Negative));
        }

        return errors;
    }

    /// <summary>Statement amount is required and zero or more; the minimum is optional, positive and not above it.</summary>
    public static IReadOnlyList<CardDraftError> ValidateStatement(decimal? amount, decimal? minimum)
    {
        var errors = new List<CardDraftError>();
        NotNegative(errors, CardField.Statement, amount);
        Positive(errors, CardField.Minimum, minimum, required: false);
        if (minimum > 0 && amount >= 0 && minimum > amount)
        {
            errors.Add(new(CardField.Minimum, CardProblem.AboveStatement));
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors.</exception>
    public Card ToCard(CardId id, BudgetMonth startMonth)
    {
        if (Validate().Count > 0)
        {
            throw new InvalidOperationException("The card draft has errors.");
        }

        Money M(decimal amount) => new(amount, Currency);
        return new Card(id, Name.Trim(), Currency, DueDay!.Value, M(EstimatedStatement!.Value), startMonth)
        {
            ClosingDay = ClosingDay,
            CreditLimit = CreditLimit is { } limit ? M(limit) : null,
            FutureInstallments = FutureInstallments is { } future ? M(future) : null,
            InterestRate = InterestRate,
            InterestPeriod = InterestPeriod,
        };
    }

    private static void Day(List<CardDraftError> errors, CardField field, int? value, bool required)
    {
        if (value is null)
        {
            if (required)
            {
                errors.Add(new(field, CardProblem.Required));
            }
        }
        else if (value is < 1 or > 31)
        {
            errors.Add(new(field, CardProblem.OutOfRange));
        }
    }

    private static void NotNegative(List<CardDraftError> errors, CardField field, decimal? value)
    {
        if (value is null)
        {
            errors.Add(new(field, CardProblem.Required));
        }
        else if (value < 0)
        {
            errors.Add(new(field, CardProblem.Negative));
        }
    }

    private static void Positive(List<CardDraftError> errors, CardField field, decimal? value, bool required)
    {
        if (value is null)
        {
            if (required)
            {
                errors.Add(new(field, CardProblem.Required));
            }
        }
        else if (value <= 0)
        {
            errors.Add(new(field, CardProblem.MustBePositive));
        }
    }
}
