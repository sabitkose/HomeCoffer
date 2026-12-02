using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

public sealed class ItemEditorViewModelTests : EditorFixture
{
    [Fact]
    public void A_new_item_starts_from_the_section_kind_the_most_used_currency_and_this_month()
    {
        var editor = NewEditor(ItemKind.Income);

        Assert.True(editor.IsNew);
        Assert.Equal(ItemKind.Income, editor.SelectedKind.Kind);
        Assert.StartsWith("TRY", editor.CurrencyText, StringComparison.Ordinal);
        Assert.Equal(Frequency.Monthly, editor.SelectedFrequency.Frequency);
        Assert.Equal(6, editor.SelectedStartMonth.Month);
        Assert.Equal(2026m, editor.StartYear);
        Assert.Null(editor.NameError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Typing_a_name_makes_a_new_item_savable()
    {
        var editor = NewEditor(ItemKind.Expense);

        editor.Name = "Gym";

        Assert.True(editor.CanSave);
    }

    [Fact]
    public void Clearing_the_name_shows_an_error()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.Name = " ";

        Assert.NotNull(editor.NameError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void A_non_numeric_or_negative_amount_blocks_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.AmountText = "abc";
        Assert.NotNull(editor.AmountError);
        Assert.False(editor.CanSave);

        editor.AmountText = "-5";
        Assert.NotNull(editor.AmountError);

        editor.AmountText = "";
        Assert.Null(editor.AmountError);
        Assert.True(editor.CanSave);
    }

    [Fact]
    public void An_unknown_currency_blocks_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.CurrencyText = "Lira";

        Assert.NotNull(editor.CurrencyError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Fields_follow_the_frequency()
    {
        var editor = NewEditor(ItemKind.Expense);

        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Weekly);
        Assert.True(editor.ShowsStartDate);
        Assert.False(editor.ShowsStartMonth);
        Assert.False(editor.ShowsDue);
        Assert.True(editor.ShowsEnd);

        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.OneTime);
        Assert.True(editor.ShowsStartMonth);
        Assert.True(editor.ShowsDue);
        Assert.False(editor.ShowsEnd);
        Assert.Equal([DueKind.None, DueKind.Date], editor.DueOptions.Select(o => o.Kind));

        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Quarterly);
        Assert.Equal([DueKind.None, DueKind.DayOfMonth], editor.DueOptions.Select(o => o.Kind));
        editor.SelectedDue = editor.DueOptions[1];
        Assert.True(editor.ShowsDueDay);
        Assert.False(editor.ShowsDueDate);
    }

    [Fact]
    public void A_due_day_out_of_range_blocks_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";
        editor.SelectedDue = editor.DueOptions.Single(o => o.Kind == DueKind.DayOfMonth);

        editor.DueDayText = "40";

        Assert.NotNull(editor.DueError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Groups_offered_match_the_kind_and_currency()
    {
        var editor = NewEditor(ItemKind.Expense);
        Assert.Contains(editor.GroupOptions, o => o.Id == Bills.Id);

        editor.SelectedGroup = editor.GroupOptions.Single(o => o.Id == Bills.Id);
        editor.CurrencyText = "USD";

        Assert.DoesNotContain(editor.GroupOptions, o => o.Id == Bills.Id);
        Assert.Null(editor.SelectedGroup.Id);
        Assert.False(editor.SelectedGroup.IsNew);

        editor.CurrencyText = "TRY";
        editor.SelectedKind = editor.KindOptions.Single(o => o.Kind == ItemKind.Income);
        Assert.DoesNotContain(editor.GroupOptions, o => o.Id == Bills.Id);
    }

    [Fact]
    public void Saving_a_new_item_stores_it_and_closes_the_dialog()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";
        editor.AmountText = "1200";
        editor.SelectedDue = editor.DueOptions.Single(o => o.Kind == DueKind.DayOfMonth);
        editor.DueDayText = "3";
        editor.SelectedEnd = editor.EndOptions.Single(o => o.Kind == EndKind.AfterOccurrences);
        editor.EndCountText = "12";

        editor.SaveCommand.Execute(null);

        var gym = Store.LoadItems().Single(i => i.Name == "Gym");
        Assert.Equal(ItemKind.Expense, gym.Kind);
        Assert.Equal(Try, gym.Currency);
        Assert.Equal(1200m, gym.PlannedAmount!.Value.Amount);
        Assert.Equal(Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 6), 3, ScheduleEnd.AfterOccurrences(12)), gym.Schedule);
        Assert.Null(Screen.Editor);
    }

    [Fact]
    public void Saving_with_a_new_group_creates_the_group_with_the_items_kind_and_currency()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Spotify";
        editor.CurrencyText = "USD";
        editor.SelectedGroup = editor.GroupOptions.Single(o => o.IsNew);
        Assert.True(editor.ShowsNewGroup);
        Assert.NotNull(editor.GroupError);

        editor.NewGroupName = "Subscriptions";
        editor.SaveCommand.Execute(null);

        var group = Store.LoadGroups().Single(g => g.Name == "Subscriptions");
        Assert.Equal(ItemKind.Expense, group.Kind);
        Assert.Equal(Usd, group.Currency);
        Assert.Equal(group.Id, Store.LoadItems().Single(i => i.Name == "Spotify").Group);
    }

    [Fact]
    public void A_new_group_name_already_used_by_a_sibling_is_refused()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gas";
        editor.SelectedGroup = editor.GroupOptions.Single(o => o.IsNew);

        editor.NewGroupName = "bills";

        Assert.NotNull(editor.GroupError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Editing_fills_the_fields_from_the_item()
    {
        var editor = EditorFor(Electricity);

        Assert.False(editor.IsNew);
        Assert.Equal("Electricity", editor.Name);
        Assert.Equal(Bills.Id, editor.SelectedGroup.Id);
        Assert.Equal("900", editor.AmountText);
        Assert.Equal(1, editor.SelectedStartMonth.Month);
    }

    [Fact]
    public void Saving_an_edit_updates_the_item()
    {
        var editor = EditorFor(Electricity);
        editor.AmountText = "950";

        editor.SaveCommand.Execute(null);

        Assert.Equal(950m, Store.LoadItem(Electricity.Id).PlannedAmount!.Value.Amount);
    }

    [Fact]
    public void A_realized_item_locks_kind_and_currency_and_cannot_be_deleted()
    {
        var editor = EditorFor(Rent);

        Assert.True(editor.IsLocked);
        Assert.False(editor.CanDelete);
        Assert.False(editor.ShowsDeleteButton);
        Assert.True(editor.ShowsDeleteBlocked);
    }

    [Fact]
    public void An_unrealized_item_is_deleted_after_confirmation()
    {
        var editor = EditorFor(Electricity);
        Assert.True(editor.CanDelete);
        Assert.False(editor.IsLocked);

        editor.DeleteCommand.Execute(null);
        Assert.True(editor.ConfirmingDelete);
        Assert.False(editor.ShowsDeleteButton);
        editor.CancelDeleteCommand.Execute(null);
        Assert.False(editor.ConfirmingDelete);

        editor.DeleteCommand.Execute(null);
        editor.ConfirmDeleteCommand.Execute(null);

        Assert.DoesNotContain(Store.LoadItems(), i => i.Id == Electricity.Id);
        Assert.Null(Screen.Editor);
    }

    [Fact]
    public void Cancel_closes_without_saving()
    {
        var editor = EditorFor(Electricity);
        editor.AmountText = "1";

        editor.CancelCommand.Execute(null);

        Assert.Null(Screen.Editor);
        Assert.Equal(900m, Store.LoadItem(Electricity.Id).PlannedAmount!.Value.Amount);
    }

    [Fact]
    public void Empty_selections_written_back_by_the_view_are_ignored()
    {
        var editor = EditorFor(Electricity);
        var kind = editor.SelectedKind;
        var frequency = editor.SelectedFrequency;
        var month = editor.SelectedStartMonth;
        var end = editor.SelectedEnd;
        var due = editor.SelectedDue;
        var canSave = editor.CanSave;

        editor.SelectedKind = null!;
        editor.SelectedFrequency = null!;
        editor.SelectedStartMonth = null!;
        editor.SelectedEnd = null!;
        editor.SelectedGroup = null!;
        editor.SelectedDue = null;
        editor.SelectedParent = null;

        Assert.Same(kind, editor.SelectedKind);
        Assert.Same(frequency, editor.SelectedFrequency);
        Assert.Same(month, editor.SelectedStartMonth);
        Assert.Same(end, editor.SelectedEnd);
        Assert.Null(editor.SelectedGroup.Id);
        Assert.False(editor.SelectedGroup.IsNew);
        Assert.Equal(due?.Kind, editor.DueOptions[0].Kind);
        Assert.Equal(canSave, editor.CanSave);
        editor.SaveCommand.Execute(null);
        Assert.Null(Screen.Editor);
    }
}
