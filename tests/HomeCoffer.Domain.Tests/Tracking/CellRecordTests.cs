using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public class CellRecordTests
{
    [Fact]
    public void Restored_record_keeps_its_frozen_plan_and_its_entries_in_order()
    {
        var itemId = ItemId.New();

        var record = CellRecord.Restore(itemId, Try, M(2026, 6), TL(15000),
            [new SubEntry(TL(100), D(2026, 6, 2)), new SubEntry(TL(50), D(2026, 6, 1))]);

        Assert.Equal((LineId)itemId, record.Line);
        Assert.Equal(M(2026, 6), record.Month);
        Assert.Equal(TL(15000), record.PlannedAtRealization);
        Assert.Equal(new[] { TL(100), TL(50) }, record.SubEntries.Select(e => e.Amount));
        Assert.Equal(TL(150), record.Actual);
    }

    [Fact]
    public void Starting_a_record_freezes_the_given_plan_and_keeps_the_first_entry()
    {
        var line = new LineId(Guid.NewGuid());

        var record = CellRecord.Start(line, Try, M(2026, 6), TL(12000), new SubEntry(TL(5000), D(2026, 6, 15)));

        Assert.Equal(line, record.Line);
        Assert.Equal(TL(12000), record.PlannedAtRealization);
        Assert.Equal(TL(5000), record.Actual);
    }

    [Fact]
    public void Starting_a_record_with_a_plan_in_another_currency_is_refused() =>
        Assert.Throws<ArgumentException>(() =>
            CellRecord.Start(new LineId(Guid.NewGuid()), Try, M(2026, 6), Dollars(10), new SubEntry(TL(100), D(2026, 6, 2))));

    [Fact]
    public void Restored_unplanned_record_has_no_plan()
    {
        var record = CellRecord.Restore(ItemId.New(), Try, M(2026, 6), null, [new SubEntry(TL(100), D(2026, 6, 2))]);

        Assert.Null(record.PlannedAtRealization);
    }

    [Fact]
    public void Restoring_without_entries_is_refused() =>
        Assert.Throws<ArgumentException>(() => CellRecord.Restore(ItemId.New(), Try, M(2026, 6), null, []));

    [Fact]
    public void Restoring_with_a_plan_in_another_currency_is_refused() =>
        Assert.Throws<ArgumentException>(() => CellRecord.Restore(ItemId.New(), Try, M(2026, 6), Dollars(10),
            [new SubEntry(TL(100), D(2026, 6, 2))]));
}
