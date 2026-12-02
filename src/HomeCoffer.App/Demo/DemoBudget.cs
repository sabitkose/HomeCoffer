using System.Globalization;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Demo;

/// <summary>
/// In-memory fictional family budget for the current year, used until local storage exists.
/// Everything planned before the current month is realized (with some variation); the current month is
/// partly realized. Changes live only as long as the app runs.
/// </summary>
public sealed class DemoBudget
{
    private readonly List<CellRecord> _records = [];

    public DemoBudget(DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        Calendar = calendar;
        var tr = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
        string N(string english, string turkish) => tr ? turkish : english;

        var lira = Currency.Parse("TRY");
        var dollar = Currency.Parse("USD");
        Money TL(decimal amount) => new(amount, lira);
        var year = calendar.YearOf(today);
        var first = year.First;

        Item Monthly(string name, ItemKind kind, Money amount, int? dueDay, GroupId? group = null) =>
            new(ItemId.New(), name, kind, amount.Currency, amount,
                Schedule.MonthBased(Frequency.Monthly, first.AddMonths(-24), dueDay, ScheduleEnd.Never)) { Group = group };

        var bills = new Group(GroupId.New(), N("Bills", "Faturalar"), ItemKind.Expense, lira, Parent: null);
        Groups = [bills];

        var salary = Monthly(N("Salary", "Maaş"), ItemKind.Income, TL(50000), dueDay: 1);
        var freelance = Monthly(N("Freelance work", "Serbest iş"), ItemKind.Income, TL(12000), dueDay: null);
        var rent = Monthly(N("Rent", "Kira"), ItemKind.Expense, TL(15000), dueDay: 5);
        var electricity = Monthly(N("Electricity", "Elektrik"), ItemKind.Expense, TL(900), dueDay: 20, bills.Id);
        var water = Monthly(N("Water", "Su"), ItemKind.Expense, TL(500), dueDay: 15, bills.Id);
        var internet = Monthly(N("Internet", "İnternet"), ItemKind.Expense, TL(450), dueDay: 10, bills.Id);
        var gas = new Item(ItemId.New(), N("Natural gas", "Doğalgaz"), ItemKind.Expense, lira, TL(1400),
            Schedule.MonthBased(Frequency.EveryTwoMonths, first, dueDay: 25, ScheduleEnd.Never)) { Group = bills.Id };
        var market = Monthly(N("Groceries", "Market"), ItemKind.Expense, TL(6000), dueDay: null);
        var phone = new Item(ItemId.New(), N("Phone installment", "Telefon taksiti"), ItemKind.Expense, lira, TL(2500),
            Schedule.MonthBased(Frequency.Monthly, first.AddMonths(-7), dueDay: 12, ScheduleEnd.AfterOccurrences(12)));
        var insurance = new Item(ItemId.New(), N("Car insurance", "Kasko"), ItemKind.Expense, lira, TL(9000),
            Schedule.MonthBased(Frequency.Yearly, first.AddMonths(2), dueDay: 15, ScheduleEnd.Never));
        var service = new Item(ItemId.New(), N("Car service", "Araç bakımı"), ItemKind.Expense, lira, TL(8000),
            Schedule.OneTime(first.AddMonths(8)));
        var streaming = Monthly(N("Streaming", "Dizi aboneliği"), ItemKind.Expense, new Money(15, dollar), dueDay: 12);

        Items = [salary, freelance, rent, electricity, water, internet, gas, market, phone, insurance, service, streaming];

        var current = calendar.MonthOf(today);
        var random = new Random(2026);
        foreach (var item in Items)
        {
            foreach (var occurrence in item.Schedule.OccurrencesIn(calendar, year))
            {
                if (occurrence.Month >= current || _records.Any(r => r.ItemId == item.Id && r.Month == occurrence.Month))
                {
                    continue;
                }

                var planned = item.PlannedAmount!.Value;
                var paidOn = occurrence.DueDate ?? calendar.RangeOf(occurrence.Month).Start.AddDays(10);
                if (item == market)
                {
                    var record = CellRecord.WithSubEntry(item, occurrence.Month, new SubEntry(TL(1200 + random.Next(0, 800)), paidOn.AddDays(-8)), calendar);
                    record.AddSubEntry(new SubEntry(TL(2000 + random.Next(0, 900)), paidOn.AddDays(2)));
                    record.AddSubEntry(new SubEntry(TL(1800 + random.Next(0, 1200)), paidOn.AddDays(12)));
                    _records.Add(record);
                }
                else
                {
                    // Bills vary a little; the rest is paid as planned.
                    var amount = item.Group == bills.Id ? planned with { Amount = Math.Round(planned.Amount * (decimal)(0.9 + random.NextDouble() * 0.2)) } : planned;
                    _records.Add(CellRecord.Realized(item, occurrence.Month, amount, paidOn, calendar));
                }
            }
        }

        // The current month is under way: salary and rent are in, groceries partly spent, freelance partly paid.
        var range = calendar.RangeOf(current);
        _records.Add(CellRecord.Realized(salary, current, TL(50000), range.Start, calendar));
        _records.Add(CellRecord.Realized(rent, current, TL(15000), range.Start.AddDays(4), calendar));
        _records.Add(CellRecord.WithSubEntry(market, current, new SubEntry(TL(2350), range.Start.AddDays(2)), calendar));
        _records.Add(CellRecord.Realized(freelance, current, TL(5000), range.Start.AddDays(1), calendar));
    }

    public PeriodCalendar Calendar { get; }

    public IReadOnlyList<Item> Items { get; }

    public IReadOnlyList<Group> Groups { get; }

    public IReadOnlyList<CellRecord> Records => _records;

    public Item Item(ItemId id) => Items.Single(i => i.Id == id);

    public CellRecord? RecordOf(ItemId item, BudgetMonth month) =>
        _records.SingleOrDefault(r => r.ItemId == item && r.Month == month);

    /// <summary>Adds an actual entry; the first one realizes the cell and freezes its plan.</summary>
    public void AddEntry(ItemId itemId, BudgetMonth month, Money amount, DateOnly date)
    {
        if (RecordOf(itemId, month) is { } record)
        {
            record.AddSubEntry(new SubEntry(amount, date));
        }
        else
        {
            _records.Add(CellRecord.Realized(Item(itemId), month, amount, date, Calendar));
        }
    }

    /// <summary>Undoes a realization: the record goes; a planned cell shows its plan again.</summary>
    public void UndoRealization(ItemId itemId, BudgetMonth month) =>
        _records.RemoveAll(r => r.ItemId == itemId && r.Month == month);
}
