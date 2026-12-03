using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>10 June 2026. Brother: 12,000 TRY, 5,000 a month on the 15th from June. Friend: 8,000 TRY, no plan.</summary>
public sealed class DebtPaymentDialogTests : EditorFixture
{
    private readonly PersonalDebt _brother = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, new Money(12000, Try),
        new Money(12000, Try), new BudgetMonth(2026, 6)) { MonthlyAmount = new Money(5000, Try), PaymentDay = 15 };

    private readonly PersonalDebt _friend = new(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, new Money(8000, Try),
        new Money(8000, Try), new BudgetMonth(2026, 6));

    public DebtPaymentDialogTests()
    {
        Store.AddDebt(_brother);
        Store.AddDebt(_friend);
    }

    private DebtsViewModel NewScreen() => new(Store, Time);

    private static string Number(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    [Fact]
    public void Box_actions_name_the_direction()
    {
        var screen = NewScreen();

        Assert.Equal(Strings.Debt_Pay, screen.PersonalDebts[0].PayText);
        Assert.Equal(Strings.Debt_AddToDebt, screen.PersonalDebts[0].IncreaseText);
        Assert.Equal(Strings.Debt_Collect, screen.Receivables[0].PayText);
        Assert.Equal(Strings.Debt_AddToReceivable, screen.Receivables[0].IncreaseText);
    }

    [Fact]
    public void Paying_suggests_the_next_plan_today_and_records_it_in_that_month()
    {
        var screen = NewScreen();
        screen.PersonalDebts[0].PayCommand.Execute(null);
        var dialog = screen.PaymentEditor!;

        Assert.True(screen.IsDialogOpen);
        Assert.Equal(DisplayText.Format(Strings.Debt_PayLabel, "Brother"), dialog.Title);
        Assert.Equal(Number(5000), dialog.AmountText);
        Assert.Equal(new DateTime(2026, 6, 10), dialog.Date);
        dialog.SaveCommand.Execute(null);

        Assert.Null(screen.PaymentEditor);
        Assert.Equal(new Money(5000, Try), Store.RecordOf(_brother.Id, new BudgetMonth(2026, 6))!.Actual);
        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, DisplayText.AmountWithCurrency(new Money(7000, Try)),
            DisplayText.AmountWithCurrency(new Money(12000, Try))), screen.PersonalDebts[0].LeftText);
    }

    [Fact]
    public void Collecting_without_a_plan_suggests_everything_left()
    {
        var screen = NewScreen();
        screen.Receivables[0].PayCommand.Execute(null);

        Assert.Equal(DisplayText.Format(Strings.Debt_CollectLabel, "Friend"), screen.PaymentEditor!.Title);
        Assert.Equal(Number(8000), screen.PaymentEditor.AmountText);
    }

    [Fact]
    public void The_payment_goes_into_the_month_its_date_falls_in()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);
        var dialog = screen.PaymentEditor!;

        dialog.Date = new DateTime(2026, 7, 3);
        Assert.Equal(DisplayText.Format(Strings.PaymentEditor_Month, DisplayText.MonthLong(new BudgetMonth(2026, 7))), dialog.MonthText);
        dialog.SaveCommand.Execute(null);

        Assert.NotNull(Store.RecordOf(_brother.Id, new BudgetMonth(2026, 7)));
    }

    [Fact]
    public void More_than_what_is_left_is_refused()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);
        var dialog = screen.PaymentEditor!;

        dialog.AmountText = "12001";

        Assert.Equal(DisplayText.Format(Strings.Debt_AboveLeft, DisplayText.AmountWithCurrency(new Money(12000, Try))), dialog.AmountError);
        Assert.False(dialog.CanSave);
        dialog.AmountText = "0";
        Assert.Equal(Strings.CardEditor_Positive, dialog.AmountError);
    }

    [Fact]
    public void Paying_everything_closes_the_record_and_an_increase_reopens_it()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);
        screen.PaymentEditor!.AmountText = "12000";
        screen.PaymentEditor.SaveCommand.Execute(null);
        Assert.True(screen.HasNoPersonalDebts);

        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), _brother.Id, new DateOnly(2026, 6, 11), new Money(1000, Try)));
        screen.Refresh();

        Assert.Single(screen.PersonalDebts);
    }

    [Fact]
    public void Adding_to_a_debt_raises_the_total_and_what_is_left()
    {
        var screen = NewScreen();
        screen.PersonalDebts[0].IncreaseCommand.Execute(null);
        var dialog = screen.IncreaseEditor!;

        Assert.False(dialog.CanSave);
        Assert.Null(dialog.AmountError); // nothing typed yet
        dialog.AmountText = "2500";
        dialog.SaveCommand.Execute(null);

        Assert.Null(screen.IncreaseEditor);
        var increase = Assert.Single(Store.LoadIncreases(_brother.Id));
        Assert.Equal(new DateOnly(2026, 6, 10), increase.Date);
        Assert.Equal(new Money(14500, Try), Store.LoadDebtState(_brother.Id).Left);
    }

    [Fact]
    public void An_increase_must_be_positive()
    {
        var screen = NewScreen();
        screen.IncreaseDebt(_friend.Id);

        screen.IncreaseEditor!.AmountText = "-5";

        Assert.Equal(Strings.CardEditor_Positive, screen.IncreaseEditor.AmountError);
        Assert.False(screen.IncreaseEditor.CanSave);
    }

    [Fact]
    public void Cancel_closes_the_dialog_without_saving()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);

        screen.PaymentEditor!.CancelCommand.Execute(null);

        Assert.Null(screen.PaymentEditor);
        Assert.False(screen.IsDialogOpen);
        Assert.Null(Store.RecordOf(_brother.Id, new BudgetMonth(2026, 6)));
    }
}
