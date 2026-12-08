using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

/// <summary>
/// The fixture's wallet counted on 1 June 2026 at 1 USD = 40 TRY, 1 g gold = 3,000 TRY; today is 10 June 2026. The
/// stub source answers each day with whatever the test puts in it, and keeps a request open until released.
/// </summary>
public sealed class SnapshotRateFetchTests : EditorFixture
{
    private static readonly ValuationUnit LiraUnit = ValuationUnit.Of(Lira);
    private readonly StubRates _rates = new();
    private readonly AssetsViewModel _screen;
    private readonly Snapshot _june;

    public SnapshotRateFetchTests()
    {
        var wallet = AddWallet(Store);
        Store.AddAsset(new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Lira, new StartPosition(20, 60000, D(2025, 6, 1))));
        _june = Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 2000));
        _screen = new AssetsViewModel(Store, Time, _rates);
    }

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    /// <summary>1 USD = <paramref name="usd"/> TRY, 1 g gold = <paramref name="goldUsd"/> USD.</summary>
    private static Dictionary<ValuationUnit, RateQuote> Quotes(DateOnly date, decimal usd, decimal goldUsd) => new()
    {
        [LiraUnit] = new(1m / usd, date), [ValuationUnit.GoldGram] = new(goldUsd, date),
    };

    private SnapshotEditorViewModel New()
    {
        _screen.NewSnapshotCommand.Execute(null);
        return Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);
    }

    private static SnapshotRateFieldViewModel Rate(SnapshotEditorViewModel editor, ValuationUnit unit) => editor.Rates.Single(r => r.Unit == unit);

    [Fact]
    public void A_new_snapshot_takes_todays_rates()
    {
        _rates.Answers[D(2026, 6, 10)] = Quotes(D(2026, 6, 10), 41m, 100m);

        var editor = New();

        Assert.Equal([D(2026, 6, 10)], _rates.Asked);
        Assert.False(editor.IsFetchingRates);
        Assert.Equal("41", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal("4100", Rate(editor, ValuationUnit.GoldGram).Text);
        Assert.Null(Rate(editor, ValuationUnit.Usd).Note);
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);
        var saved = Store.LoadSnapshots().Single(s => s.Id != _june.Id);
        Assert.Equal((decimal?)41m, saved.Rates.ShownIn(ValuationUnit.Usd, LiraUnit));
    }

    [Fact]
    public async Task Last_rates_wait_while_fetching_and_typed_rates_are_never_replaced()
    {
        _rates.Hold = true;
        _rates.Answers[D(2026, 6, 10)] = Quotes(D(2026, 6, 10), 41m, 100m);
        var editor = New();

        Assert.True(editor.IsFetchingRates);
        Assert.Equal("40", Rate(editor, ValuationUnit.Usd).Text);
        Rate(editor, ValuationUnit.Usd).Text = "42";
        _rates.Release();
        await editor.RatesFetched;

        Assert.False(editor.IsFetchingRates);
        Assert.Equal("42", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal("4100", Rate(editor, ValuationUnit.GoldGram).Text);
    }

    [Fact]
    public void A_rate_of_another_day_says_so()
    {
        _rates.Answers[D(2026, 6, 7)] = Quotes(D(2026, 6, 5), 41m, 100m);
        var editor = New();

        editor.Date = new DateTime(2026, 6, 7);

        Assert.Equal("41", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal(DisplayText.Format(Strings.SnapshotEditor_RateFrom, DisplayText.LongDate(D(2026, 6, 5))), Rate(editor, ValuationUnit.Usd).Note);
    }

    [Fact]
    public void A_rate_not_found_keeps_the_last_one_and_says_so()
    {
        _rates.Answers[D(2026, 6, 10)] = new() { [LiraUnit] = new(1m / 41m, D(2026, 6, 10)) };

        var editor = New();

        Assert.Equal("41", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal("3000", Rate(editor, ValuationUnit.GoldGram).Text);
        Assert.Equal(Strings.SnapshotEditor_RateNotFoundKept, Rate(editor, ValuationUnit.GoldGram).Note);
        Rate(editor, ValuationUnit.GoldGram).Text = "4000";
        Assert.Null(Rate(editor, ValuationUnit.GoldGram).Note);
    }

    [Fact]
    public void A_new_date_without_rates_goes_back_to_the_last_ones()
    {
        _rates.Answers[D(2026, 6, 10)] = Quotes(D(2026, 6, 10), 41m, 100m);
        var editor = New();

        editor.Date = new DateTime(2026, 6, 9);

        Assert.Equal("40", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal(Strings.SnapshotEditor_RateNotFoundKept, Rate(editor, ValuationUnit.Usd).Note);
    }

    [Fact]
    public async Task A_new_date_fetches_again_and_a_late_answer_for_the_old_date_is_dropped()
    {
        _rates.Hold = true;
        _rates.Answers[D(2026, 6, 10)] = Quotes(D(2026, 6, 10), 41m, 100m);
        _rates.Answers[D(2026, 6, 8)] = Quotes(D(2026, 6, 8), 39m, 100m);
        var editor = New();

        editor.Date = new DateTime(2026, 6, 8);
        _rates.Release();
        await editor.RatesFetched;

        Assert.Equal([D(2026, 6, 10), D(2026, 6, 8)], _rates.Asked);
        Assert.Equal("39", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal("3900", Rate(editor, ValuationUnit.GoldGram).Text);
    }

    [Fact]
    public void A_future_or_taken_date_fetches_nothing()
    {
        var editor = New();

        editor.Date = new DateTime(2026, 6, 20);
        editor.Date = new DateTime(2026, 6, 1);

        Assert.Equal([D(2026, 6, 10)], _rates.Asked);
    }

    [Fact]
    public void An_edited_snapshot_keeps_its_frozen_rates()
    {
        _rates.Answers[D(2026, 6, 1)] = Quotes(D(2026, 6, 1), 41m, 100m);

        _screen.SnapshotRows.Single(r => r.Id == _june.Id).EditCommand.Execute(null);
        var editor = Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);

        Assert.Empty(_rates.Asked);
        Assert.Equal("40", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal("3000", Rate(editor, ValuationUnit.GoldGram).Text);
    }

    private sealed class StubRates : IRateSource
    {
        private readonly List<TaskCompletionSource> _held = [];

        public Dictionary<DateOnly, Dictionary<ValuationUnit, RateQuote>> Answers { get; } = [];

        public List<DateOnly> Asked { get; } = [];

        public bool Hold { get; set; }

        public void Release()
        {
            Hold = false;
            _held.ForEach(h => h.SetResult());
        }

        public async Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken)
        {
            Asked.Add(day);
            if (Hold)
            {
                var held = new TaskCompletionSource();
                _held.Add(held);
                await held.Task.ConfigureAwait(true);
            }

            return Answers.TryGetValue(day, out var quotes) ? quotes : [];
        }
    }
}
