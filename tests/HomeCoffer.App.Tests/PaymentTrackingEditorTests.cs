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
    public void An_item_row_opens_its_editor_and_a_group_row_does_not()
    {
        var lines = Screen.Rows.OfType<LineRowViewModel>().ToArray();
        var rent = lines.Single(l => l.Label == "Rent");

        Assert.True(rent.IsItem);
        rent.EditCommand!.Execute(null);
        Assert.Equal("Rent", Screen.Editor!.Name);
        Assert.Null(lines.Single(l => l.Label == "Bills").EditCommand);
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
}
