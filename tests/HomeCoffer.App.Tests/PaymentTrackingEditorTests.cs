using HomeCoffer.Domain.Periods;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

public sealed class PaymentTrackingEditorTests : EditorFixture
{
    [Fact]
    public void Each_section_heading_adds_an_item_of_its_kind()
    {
        var sections = Screen.Rows.OfType<SectionRowViewModel>().ToArray();

        sections[0].AddCommand.Execute(null);
        Assert.Equal(ItemKind.Income, Screen.Editor!.SelectedKind.Kind);

        sections[1].AddCommand.Execute(null);
        Assert.Equal(ItemKind.Expense, Screen.Editor!.SelectedKind.Kind);
    }

    [Fact]
    public void An_item_row_opens_its_editor()
    {
        var rent = Screen.Rows.OfType<LineRowViewModel>().Single(l => l.Label == "Rent");

        Assert.True(rent.IsItem);
        rent.EditCommand!.Execute(null);
        Assert.Equal("Rent", Screen.Editor!.Name);
    }

    [Fact]
    public void A_group_row_renames_and_deletes_its_group()
    {
        LineRowViewModel Row(string label) => Screen.Rows.OfType<LineRowViewModel>().Single(l => l.Label == label);

        Row("Bills").EditCommand!.Execute(null);
        var dialog = Assert.IsType<GroupEditorViewModel>(Screen.Details);
        dialog.Name = " ";
        dialog.SaveCommand.Execute(null);
        Assert.NotNull(dialog.NameError);
        dialog.Name = "Utilities";
        dialog.SaveCommand.Execute(null);
        Assert.False(Screen.IsDialogOpen);

        Row("Utilities").EditCommand!.Execute(null);
        var delete = Assert.IsType<GroupEditorViewModel>(Screen.Details);
        delete.ConfirmDeleteCommand.Execute(null); // not asked yet
        Assert.Contains(Store.LoadGroups(), g => g.Name == "Utilities");
        delete.DeleteCommand.Execute(null);
        delete.ConfirmDeleteCommand.Execute(null);

        Assert.DoesNotContain(Screen.Rows.OfType<LineRowViewModel>(), l => l.Label == "Utilities");
    }

    [Fact]
    public void An_item_hidden_in_this_year_is_announced_after_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Car insurance";
        editor.AmountText = "14000";
        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Yearly);
        editor.StartYear = 2027;

        editor.SaveCommand.Execute(null);

        Assert.NotNull(Screen.Notice);
        Screen.DismissNoticeCommand.Execute(null);
        Assert.Null(Screen.Notice);
    }

    [Fact]
    public void No_notice_when_the_item_is_visible_or_show_all_is_on()
    {
        var visible = NewEditor(ItemKind.Expense);
        visible.Name = "Gym";
        visible.AmountText = "1200";
        visible.SaveCommand.Execute(null);
        Assert.Null(Screen.Notice);

        Screen.ShowAll = true;
        var hidden = NewEditor(ItemKind.Expense);
        hidden.Name = "Repairs";
        hidden.SaveCommand.Execute(null);
        Assert.Null(Screen.Notice);
    }

    [Fact]
    public void Saved_and_deleted_items_show_in_the_grid_right_away()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";
        editor.AmountText = "1200";
        editor.SaveCommand.Execute(null);
        Assert.Contains(Screen.Rows.OfType<LineRowViewModel>(), l => l.Label == "Gym");

        Screen.EditItem(Store.LoadItems().Single(i => i.Name == "Gym").Id);
        Screen.Editor!.DeleteCommand.Execute(null);
        Screen.Editor!.ConfirmDeleteCommand.Execute(null);
        Assert.DoesNotContain(Screen.Rows.OfType<LineRowViewModel>(), l => l.Label == "Gym");
    }

    [Fact]
    public void A_dialog_is_open_while_the_editor_or_the_details_are_shown()
    {
        Assert.False(Screen.IsDialogOpen);

        Screen.AddItem(ItemKind.Expense);
        Assert.True(Screen.IsDialogOpen);
        Screen.CloseEditor();
        Assert.False(Screen.IsDialogOpen);

        Screen.OpenDetails(Rent.Id, new BudgetMonth(2026, 1));
        Assert.True(Screen.IsDialogOpen);
        Screen.CloseDetails();
        Assert.False(Screen.IsDialogOpen);
    }

    [Fact]
    public void Changing_the_year_clears_the_notice()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Car insurance";
        editor.AmountText = "14000";
        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Yearly);
        editor.StartYear = 2027;
        editor.SaveCommand.Execute(null);
        Assert.NotNull(Screen.Notice);

        Screen.SelectedYear = new BudgetYear(2027, 1);

        Assert.Null(Screen.Notice);
    }
}
