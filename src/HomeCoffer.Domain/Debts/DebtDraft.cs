using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Debts;

public enum DebtField
{
    Counterparty,
    Total,
    StartRemaining,
    MonthlyAmount,
    PaymentDay,
    InterestRate,
}

public enum DebtProblem
{
    Required,
    MustBePositive,
    Negative,
    OutOfRange,
    AboveTotal,
}

public readonly record struct DebtDraftError(DebtField Field, DebtProblem Problem);

/// <summary>The values of the debt / receivable dialog as entered. A blank "remaining at start" means the whole total.</summary>
public sealed record DebtDraft
{
    public DebtDirection Direction { get; init; }

    public string Counterparty { get; init; } = "";

    public Currency Currency { get; init; }

    public decimal? Total { get; init; }

    public decimal? StartRemaining { get; init; }

    public decimal? MonthlyAmount { get; init; }

    public int? PaymentDay { get; init; }

    public DateOnly? DueDate { get; init; }

    public decimal? InterestRate { get; init; }

    public InterestPeriod InterestPeriod { get; init; }

    public string? Note { get; init; }

    public static DebtDraft New(DebtDirection direction, Currency currency) => new() { Direction = direction, Currency = currency };

    public static DebtDraft FromDebt(PersonalDebt debt)
    {
        ArgumentNullException.ThrowIfNull(debt);
        return new DebtDraft
        {
            Direction = debt.Direction,
            Counterparty = debt.Counterparty,
            Currency = debt.Currency,
            Total = debt.Total.Amount,
            StartRemaining = debt.StartRemaining.Amount,
            MonthlyAmount = debt.MonthlyAmount?.Amount,
            PaymentDay = debt.PaymentDay,
            DueDate = debt.DueDate,
            InterestRate = debt.InterestRate,
            InterestPeriod = debt.InterestPeriod,
            Note = debt.Note,
        };
    }

    public IReadOnlyList<DebtDraftError> Validate()
    {
        var errors = new List<DebtDraftError>();
        if (string.IsNullOrWhiteSpace(Counterparty))
        {
            errors.Add(new(DebtField.Counterparty, DebtProblem.Required));
        }

        if (Total is null)
        {
            errors.Add(new(DebtField.Total, DebtProblem.Required));
        }
        else if (Total <= 0)
        {
            errors.Add(new(DebtField.Total, DebtProblem.MustBePositive));
        }

        if (StartRemaining <= 0)
        {
            errors.Add(new(DebtField.StartRemaining, DebtProblem.MustBePositive));
        }
        else if (StartRemaining > Total && Total > 0)
        {
            errors.Add(new(DebtField.StartRemaining, DebtProblem.AboveTotal));
        }

        if (MonthlyAmount <= 0)
        {
            errors.Add(new(DebtField.MonthlyAmount, DebtProblem.MustBePositive));
        }
        else if (MonthlyAmount is null && PaymentDay is not null)
        {
            errors.Add(new(DebtField.MonthlyAmount, DebtProblem.Required));
        }

        if (PaymentDay is < 1 or > 31)
        {
            errors.Add(new(DebtField.PaymentDay, DebtProblem.OutOfRange));
        }
        else if (PaymentDay is null && MonthlyAmount is not null)
        {
            errors.Add(new(DebtField.PaymentDay, DebtProblem.Required));
        }

        if (InterestRate < 0)
        {
            errors.Add(new(DebtField.InterestRate, DebtProblem.Negative));
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors.</exception>
    public PersonalDebt ToDebt(PersonalDebtId id, BudgetMonth startMonth)
    {
        if (Validate().Count > 0)
        {
            throw new InvalidOperationException("The debt draft has errors.");
        }

        Money M(decimal amount) => new(amount, Currency);
        return new PersonalDebt(id, Direction, Counterparty.Trim(), Currency, M(Total!.Value), M(StartRemaining ?? Total.Value), startMonth)
        {
            MonthlyAmount = MonthlyAmount is { } monthly ? M(monthly) : null,
            PaymentDay = PaymentDay,
            DueDate = DueDate,
            InterestRate = InterestRate,
            InterestPeriod = InterestPeriod,
            Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
        };
    }

    /// <summary>The monthly amount or the payment day differs: the plan starts again from the next payment day.</summary>
    public bool ChangesPlanOf(PersonalDebt existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        return MonthlyAmount != existing.MonthlyAmount?.Amount || PaymentDay != existing.PaymentDay;
    }
}
