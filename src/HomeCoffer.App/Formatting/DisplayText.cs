using System.Globalization;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Formatting;

/// <summary>Turns domain values into localized display text using the current culture.</summary>
public static class DisplayText
{
    private static CultureInfo Culture => CultureInfo.CurrentCulture;

    /// <summary>What stands for a figure while amounts are hidden.</summary>
    public const string Mask = "••••";

    /// <summary>"Hide amounts": every money amount and quantity is shown as <see cref="Mask"/>. A device setting.</summary>
    public static bool HideAmounts { get; set; }

    /// <summary><paramref name="text"/>, or the mask while amounts are hidden; a minus sign stays.</summary>
    public static string Hideable(decimal value, string text) => !HideAmounts ? text : value < 0 ? "-" + Mask : Mask;

    /// <summary>Shows the figures until disposed, for files the person asked to export.</summary>
    public static IDisposable ShowAmounts() => new Shown();

    private sealed class Shown : IDisposable
    {
        private readonly bool _hidden = HideAmounts;

        public Shown() => HideAmounts = false;

        public void Dispose() => HideAmounts = _hidden;
    }

    /// <summary>Amount without currency, grouped, up to two decimals (17.000 or 15,99).</summary>
    public static string Amount(Money money) => Hideable(money.Amount, money.Amount.ToString("#,0.##", Culture));

    public static string AmountWithCurrency(Money money) => $"{Amount(money)} {money.Currency.Code}";

    public static string MonthShort(BudgetMonth month) => Culture.DateTimeFormat.GetAbbreviatedMonthName(month.Month);

    public static string MonthLong(BudgetMonth month) =>
        $"{Culture.DateTimeFormat.GetMonthName(month.Month)} {month.Year}";

    public static string Date(DateOnly date) => date.ToString("d", Culture);

    public static string LongDate(DateOnly date) => date.ToString("D", Culture);

    public static string Status(CellStatus status) => status switch
    {
        CellStatus.Planned => Strings.Status_Planned,
        CellStatus.Overdue => Strings.Status_Overdue,
        CellStatus.Realized => Strings.Status_Realized,
        _ => Strings.Status_Empty,
    };

    public static string LoanFrequency(LoanFrequency frequency) => frequency switch
    {
        Domain.Loans.LoanFrequency.Weekly => Strings.Frequency_Weekly,
        Domain.Loans.LoanFrequency.Biweekly => Strings.Frequency_Biweekly,
        _ => Strings.Frequency_Monthly,
    };

    public static string Frequency(Frequency frequency) => frequency switch
    {
        Domain.Scheduling.Frequency.OneTime => Strings.Frequency_OneTime,
        Domain.Scheduling.Frequency.Weekly => Strings.Frequency_Weekly,
        Domain.Scheduling.Frequency.Biweekly => Strings.Frequency_Biweekly,
        Domain.Scheduling.Frequency.Monthly => Strings.Frequency_Monthly,
        Domain.Scheduling.Frequency.EveryTwoMonths => Strings.Frequency_EveryTwoMonths,
        Domain.Scheduling.Frequency.Quarterly => Strings.Frequency_Quarterly,
        Domain.Scheduling.Frequency.SemiAnnual => Strings.Frequency_SemiAnnual,
        Domain.Scheduling.Frequency.Yearly => Strings.Frequency_Yearly,
        _ => frequency.ToString(),
    };

    public static string Format(string format, params object[] args) => string.Format(Culture, format, args);
}
