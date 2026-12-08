using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.ExchangeRates.Tests;

public sealed class OnlineRatesTests
{
    private const string Jsdelivr = "https://cdn.jsdelivr.net/npm/@fawazahmed0/currency-api@{0}/v1/currencies/usd.min.json";
    private const string Mirror = "https://{0}.currency-api.pages.dev/v1/currencies/usd.min.json";
    private const string Ecb = "https://api.frankfurter.dev/v1/{0}?base=USD";

    private static readonly ValuationUnit Lira = ValuationUnit.Of(Currency.Parse("TRY"));
    private static readonly ValuationUnit Euro = ValuationUnit.Of(Currency.Parse("EUR"));
    private static readonly DateOnly Friday = new(2025, 5, 30);
    private static readonly DateOnly Sunday = new(2025, 6, 1);

    private static string At(string format, string tag) => string.Format(System.Globalization.CultureInfo.InvariantCulture, format, tag);

    private static string CurrencyApi(string date) =>
        "{\"date\":\"" + date + "\",\"usd\":{\"try\":40,\"eur\":0.8,\"xau\":0.0003215074656862798,\"xag\":0.03215074656862798,\"usd\":1,\"btc\":0.00001,\"1inch\":5,\"bad\":\"x\",\"zero\":0}}";

    private static Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> Fetch(StubHttp http, DateOnly day) =>
        OnlineRates.Create(http.Client()).FetchAsync(day, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Currency_api_gives_currencies_gold_per_gram_and_crypto_with_the_day()
    {
        var http = new StubHttp().Answer(At(Jsdelivr, "2025-06-01"), CurrencyApi("2025-06-01"));

        var quotes = await Fetch(http, Sunday);

        Assert.Equal(new RateQuote(0.025m, Sunday), quotes[Lira]);
        Assert.Equal(new RateQuote(1.25m, Sunday), quotes[Euro]);
        Assert.Equal(100m, Math.Round(quotes[ValuationUnit.GoldGram].UsdPerUnit, 6));
        Assert.Equal(1m, Math.Round(quotes[ValuationUnit.MetalGram(HomeCoffer.Domain.Assets.Metal.Silver)].UsdPerUnit, 6));
        Assert.Equal(100000m, quotes[ValuationUnit.Of(Currency.Parse("BTC"))].UsdPerUnit);
        Assert.False(quotes.ContainsKey(ValuationUnit.Usd));
        Assert.Equal(5, quotes.Count);
        Assert.Single(http.Asked);
    }

    [Fact]
    public async Task The_mirror_is_asked_when_jsdelivr_fails()
    {
        var http = new StubHttp().Answer(At(Mirror, "2025-06-01"), CurrencyApi("2025-06-01"));

        var quotes = await Fetch(http, Sunday);

        Assert.Equal(0.025m, quotes[Lira].UsdPerUnit);
    }

    [Fact]
    public async Task The_latest_file_is_used_for_a_day_not_published_yet_but_never_when_it_is_newer()
    {
        var latest = new StubHttp().Answer(At(Jsdelivr, "latest"), CurrencyApi("2025-05-30"));
        Assert.Equal(Friday, (await Fetch(latest, Sunday))[Lira].Date);

        var newer = new StubHttp().Answer(At(Jsdelivr, "latest"), CurrencyApi("2025-06-02"));
        Assert.Empty(await Fetch(newer, Sunday));
    }

    [Fact]
    public async Task The_central_bank_is_asked_when_currency_api_has_nothing_and_its_day_is_kept()
    {
        var http = new StubHttp().Answer(At(Ecb, "2025-06-01"), """{"amount":1.0,"base":"USD","date":"2025-05-30","rates":{"EUR":0.8,"TRY":40}}""");

        var quotes = await Fetch(http, Sunday);

        Assert.Equal(new RateQuote(0.025m, Friday), quotes[Lira]);
        Assert.Equal(new RateQuote(1.25m, Friday), quotes[Euro]);
        Assert.False(quotes.ContainsKey(ValuationUnit.GoldGram));
    }

    [Fact]
    public async Task Offline_or_broken_answers_give_nothing()
    {
        Assert.Empty(await Fetch(new StubHttp { Offline = true }, Sunday));
        var broken = new StubHttp().Answer(At(Jsdelivr, "2025-06-01"), "{ not json").Answer(At(Ecb, "2025-06-01"), """{"date":"2025-05-30"}""");
        Assert.Empty(await Fetch(broken, Sunday));
    }

    [Fact]
    public async Task Requests_carry_only_the_date()
    {
        var http = new StubHttp { Offline = true };

        await Fetch(http, Sunday);

        Assert.All(http.Asked, uri => Assert.True(uri.Query is "" or "?base=USD"));
        Assert.Equal(5, http.Asked.Count);
    }
}
