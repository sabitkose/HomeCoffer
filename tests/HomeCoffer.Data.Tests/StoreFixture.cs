using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Data.Tests;

/// <summary>Fictional family data, a fixed clock and a reader for the change log.</summary>
internal static class StoreFixture
{
    public static readonly Currency Try = Currency.Parse("TRY");
    public static readonly Currency Usd = Currency.Parse("USD");
    public static readonly DateTimeOffset Now = new(2026, 6, 10, 9, 30, 0, TimeSpan.Zero);

    public static Money TL(decimal amount) => new(amount, Try);

    public static Money Dollars(decimal amount) => new(amount, Usd);

    public static BudgetMonth M(int y, int m) => new(y, m);

    public static DateOnly D(int y, int m, int d) => new(y, m, d);

    public static BudgetStore NewStore(BudgetDatabase database) => new(database, new FixedTime(Now));

    public static Item Monthly(string name, ItemKind kind, Money planned, int? dueDay = null, GroupId? group = null) =>
        new(ItemId.New(), name, kind, planned.Currency, planned,
            Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay, ScheduleEnd.Never)) { Group = group };

    public static List<LogRow> Log(BudgetDatabase database)
    {
        using var command = database.Command("SELECT kind, device_id, at_utc, payload, seq FROM change_log ORDER BY seq;");
        using var reader = command.ExecuteReader();
        var rows = new List<LogRow>();
        while (reader.Read())
        {
            rows.Add(new LogRow(reader.GetString(0), Guid.Parse(reader.GetString(1)), reader.GetString(2), reader.GetString(3), reader.GetInt64(4)));
        }

        return rows;
    }

    public sealed record LogRow(string Kind, Guid DeviceId, string AtUtc, string Payload, long Seq);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
