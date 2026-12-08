using System.Globalization;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Demo;

/// <summary>
/// Fictional family budget written into an empty database when the app starts with --demo (instead of the setup
/// wizard). Everything planned before the current month is realized (with some variation); the current month is
/// partly realized; a home loan is paid up to last month; a gold account has a purchase this budget year and a value from last month; a wallet and a bank account are counted, with the gold, in two snapshots (first day of last month and of this month). Delete the database file to start over.
/// </summary>
public static class DemoData
{
    public static void Seed(BudgetStore store, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(store);
        var calendar = store.Calendar;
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

        Item[] items = [salary, freelance, rent, electricity, water, internet, gas, market, phone, insurance, service, streaming];
        store.AddGroup(bills);
        foreach (var item in items)
        {
            store.AddItem(item);
        }

        var current = calendar.MonthOf(today);
        var random = new Random(2026);
        static IEnumerable<BudgetYear> Years(BudgetYear from, BudgetYear to)
        {
            for (var y = from; y.StartYear <= to.StartYear; y = y.Next())
            {
                yield return y;
            }
        }

        foreach (var item in items)
        {
            // Every past month since the item started is paid: overdue cells do not lapse with the budget year.
            var occurrences = Years(calendar.YearOf(item.Schedule.FirstMonth(calendar)), year)
                .SelectMany(y => item.Schedule.OccurrencesIn(calendar, y));
            foreach (var occurrence in occurrences)
            {
                if (occurrence.Month >= current || store.RecordOf(item.Id, occurrence.Month) is not null)
                {
                    continue;
                }

                var planned = item.PlannedAmount!.Value;
                var paidOn = occurrence.DueDate ?? calendar.RangeOf(occurrence.Month).Start.AddDays(10);
                if (item == market)
                {
                    store.AddEntry(item.Id, occurrence.Month, TL(1200 + random.Next(0, 800)), paidOn.AddDays(-8));
                    store.AddEntry(item.Id, occurrence.Month, TL(2000 + random.Next(0, 900)), paidOn.AddDays(2));
                    store.AddEntry(item.Id, occurrence.Month, TL(1800 + random.Next(0, 1200)), paidOn.AddDays(12));
                }
                else
                {
                    // Bills vary a little; the rest is paid as planned.
                    var amount = item.Group == bills.Id
                        ? planned with { Amount = Math.Round(planned.Amount * (decimal)(0.9 + random.NextDouble() * 0.2)) }
                        : planned;
                    store.AddEntry(item.Id, occurrence.Month, amount, paidOn);
                }
            }
        }

        // The current month is under way: salary and rent are in, groceries partly spent, freelance partly paid.
        var range = calendar.RangeOf(current);
        store.AddEntry(salary.Id, current, TL(50000), range.Start);
        store.AddEntry(rent.Id, current, TL(15000), range.Start.AddDays(4));
        store.AddEntry(market.Id, current, TL(2350), range.Start.AddDays(2));
        store.AddEntry(freelance.Id, current, TL(5000), range.Start.AddDays(1));

        // A card paid in full every month except last month, partly: this month's plan shows the carry-over.
        var card = new Card(CardId.New(), N("Credit card", "Kredi kartı"), lira, DueDay: 15, TL(12000), StartMonth: first)
        {
            CreditLimit = TL(100000), FutureInstallments = TL(20000), InterestRate = 4.25m, InterestPeriod = InterestPeriod.Monthly,
        };
        store.AddCard(card, new Statement(card.Id, first, TL(11800)));
        for (var month = first; month < current; month = month.Next())
        {
            var amount = month == current.Previous() ? TL(5000) : month == first ? TL(11800) : TL(12000);
            store.AddEntry(card.Id, month, amount, card.DueDateIn(month, calendar));
        }

        // A debt to a relative paid back monthly (last month only partly) and money lent to a friend, due in two months.
        var brother = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, N("Brother", "Kardeşim"), lira, TL(60000), TL(60000), first)
        {
            MonthlyAmount = TL(5000), PaymentDay = 10, Note = N("For the car", "Araba için"),
        };
        store.AddDebt(brother);
        for (var month = first; month < current; month = month.Next())
        {
            var amount = month == current.Previous() ? TL(3000) : TL(5000);
            store.AddEntry(brother.Id, month, amount, DueDays.In(10, month, calendar));
        }

        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, N("Friend", "Arkadaşım"), lira, TL(8000), TL(8000), current)
        {
            DueDate = calendar.RangeOf(current.AddMonths(2)).Start.AddDays(19),
        };
        store.AddDebt(friend);

        // A home loan paid on the 10th of every month; last month's bank statement gave the remaining principal.
        var homeLoan = new Loan(LoanId.New(), N("Home loan", "Konut kredisi"), lira)
        {
            InterestRate = 2.79m, InterestPeriod = InterestPeriod.Monthly, OriginalAmount = TL(1500000), TotalInstalments = 180,
        };
        store.AddLoan(homeLoan, new LoanStart(
            new PlanSegment(Guid.NewGuid(), homeLoan.Id, LoanFrequency.Monthly, DueDays.In(10, first, calendar), 10, TL(25000), 120,
                SegmentSource.Initial),
            new PrincipalRecord(Guid.NewGuid(), homeLoan.Id, calendar.RangeOf(first).Start, TL(1250000), PrincipalSource.Initial)));
        for (var month = first; month < current; month = month.Next())
        {
            store.AddEntry(homeLoan.Id, month, TL(25000), DueDays.In(10, month, calendar));
        }

        if (current > first)
        {
            store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), homeLoan.Id, DueDays.In(10, current.Previous(), calendar), TL(1187000),
                PrincipalSource.Instalment));
        }

        // A family of three; the gold belongs to Mum, the other accounts are shared.
        var mum = new FamilyMember(FamilyMemberId.New(), N("Mum", "Anne"));
        store.SaveFamilyMembers([mum, new FamilyMember(FamilyMemberId.New(), N("Dad", "Baba")), new FamilyMember(FamilyMemberId.New(), "Ali")]);

        // A gold account: 20 g held from a year before the budget year, 5 g bought on its first day, valued last month.
        var gold = new Asset(AssetId.New(), N("Gold", "Altın"), AssetKind.Metal, null, lira,
            new StartPosition(20, 60000, calendar.RangeOf(first).Start.AddYears(-1))) { Owner = mum.Id };
        store.AddAsset(gold);
        store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, calendar.RangeOf(first).Start, 5, TL(17500)));
        store.AddAssetValue(new AssetValue(Guid.NewGuid(), gold.Id, calendar.RangeOf(current.Previous()).Start, TL(90000)));

        // A wallet and a bank account, counted with the gold in two snapshots; debt lines are computed, rates are fictional.
        var wallet = new Asset(AssetId.New(), N("Wallet", "Cüzdan"), AssetKind.Cash, lira, lira);
        var bank = new Asset(AssetId.New(), N("Bank account", "Banka hesabı"), AssetKind.BankAccount, lira, lira);
        store.AddAsset(wallet);
        store.AddAsset(bank);
        var tryUnit = ValuationUnit.Of(lira);
        store.SaveUnitSettings(lira, [tryUnit, ValuationUnit.Usd, ValuationUnit.GoldGram]);
        var sources = SnapshotData.Sources(store);
        var goldState = store.LoadAssetState(gold.Id);
        void AddSnapshot(BudgetMonth month, decimal cash, decimal balance, decimal usd, decimal goldGram)
        {
            var date = calendar.RangeOf(month).Start;
            var goldLine = SnapshotPrefill.Account(goldState, date, [])!;
            var rates = RateTable.FromShown(tryUnit, new Dictionary<ValuationUnit, decimal>
            {
                [ValuationUnit.Usd] = usd, [ValuationUnit.GoldGram] = goldGram,
            });
            store.AddSnapshot(new Snapshot(SnapshotId.New(), date, rates,
                [new SnapshotAccountLine(wallet.Id, cash), new SnapshotAccountLine(bank.Id, balance), goldLine],
                SnapshotDebts.Compute(sources, date, calendar)));
        }

        AddSnapshot(current.Previous(), 3500, 42000, 40, 3000);
        AddSnapshot(current, 4200, 45500, 41, 3100);
    }
}
