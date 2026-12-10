using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

public sealed class ShellSyncTests : EditorFixture
{
    [Fact]
    public void The_shell_names_the_member_this_device_belongs_to()
    {
        var mom = new FamilyMember(FamilyMemberId.New(), "Mom");
        Store.SaveFamilyMembers([mom]);

        Assert.Equal(DisplayText.Format(Strings.Shell_ThisDevice, "Mom"),
            new ShellViewModel(Store, Time, member: mom.Id).MemberText);
        Assert.Null(new ShellViewModel(Store, Time).MemberText);
    }

    [Fact]
    public void Received_changes_wait_for_an_open_dialog_and_are_then_announced()
    {
        using var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.ShowPaymentTrackingCommand.Execute(null);
        shell.PaymentTracking.AddItem(ItemKind.Expense);
        Assert.True(shell.PaymentTracking.IsDialogOpen);

        shell.OnReceived(2);
        Assert.Null(shell.SyncNotice);

        shell.PaymentTracking.CloseEditor();
        Assert.Equal(DisplayText.Format(Strings.Sync_Received, 2), shell.SyncNotice);
    }
}
