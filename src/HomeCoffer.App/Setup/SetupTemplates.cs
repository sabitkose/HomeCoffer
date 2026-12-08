using System.Globalization;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Setup;

/// <summary>A template name in every UI language; <see cref="Text"/> follows the current one.</summary>
public sealed record TemplateName(string English, string Turkish)
{
    public string Text => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? Turkish : English;
}

/// <summary>A ready-made item: kind, frequency, group and, for items not paid monthly, the usual first month (1–12).</summary>
public sealed record ItemTemplate(TemplateName Name, ItemKind Kind, Frequency Frequency, TemplateName? Group = null, int? UsualMonth = null);

/// <summary>A suggested asset account; <see cref="HeldCurrency"/> is null for cash and bank accounts, which hold the main currency.</summary>
public sealed record AssetTemplate(TemplateName Name, AssetKind Kind, Currency? HeldCurrency = null);

/// <summary>Ready-made items and suggested asset accounts by country. Built into the app; no internet needed.</summary>
public static class SetupTemplates
{
    /// <summary>Countries with their own lists; every other country gets the generic list.</summary>
    public static IReadOnlyList<string> Countries { get; } = ["TR", "US", "GB"];

    private static readonly TemplateName Bills = new("Bills", "Faturalar");
    private static readonly TemplateName Utilities = new("Utilities", "Faturalar");

    private static readonly ItemTemplate[] Income =
    [
        new(new("Salary", "Maaş"), ItemKind.Income, Frequency.Monthly),
        new(new("Rental income", "Kira geliri"), ItemKind.Income, Frequency.Monthly),
        new(new("Side income", "Ek gelir"), ItemKind.Income, Frequency.Monthly),
    ];

    public static IReadOnlyList<ItemTemplate> Items(string country) =>
    [
        .. Income,
        .. country switch
        {
            "TR" => Turkey,
            "US" => UnitedStates,
            "GB" => UnitedKingdom,
            _ => Generic,
        },
    ];

    /// <summary>
    /// Cash and bank accounts in the main currency, US dollars and euros unless one is the main currency, gold in
    /// grams, a home and a car.
    /// </summary>
    public static IReadOnlyList<AssetTemplate> Assets(Currency main)
    {
        var usd = Currency.Parse("USD");
        var eur = Currency.Parse("EUR");
        var list = new List<AssetTemplate>
        {
            new(new("Cash", "Nakit"), AssetKind.Cash),
            new(new("Bank account", "Banka hesabı"), AssetKind.BankAccount),
            new(new("Savings account", "Birikim hesabı"), AssetKind.BankAccount),
        };
        if (main != usd)
        {
            list.Add(new(new("US dollars", "Dolar"), AssetKind.Currency, usd));
        }

        if (main != eur)
        {
            list.Add(new(new("Euros", "Euro"), AssetKind.Currency, eur));
        }

        list.Add(new(new("Gold (grams)", "Gram altın"), AssetKind.Metal));
        list.Add(new(new("Home", "Ev"), AssetKind.Home));
        list.Add(new(new("Car", "Araba"), AssetKind.Car));
        return list;
    }

    private static readonly ItemTemplate[] Turkey =
    [
        new(new("Rent", "Kira"), ItemKind.Expense, Frequency.Monthly),
        new(new("Building fee", "Aidat"), ItemKind.Expense, Frequency.Monthly),
        new(new("Electricity", "Elektrik"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Water", "Su"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Natural gas", "Doğalgaz"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Internet", "İnternet"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Mobile phone", "Cep telefonu"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Groceries", "Market"), ItemKind.Expense, Frequency.Monthly),
        new(new("Motor vehicle tax (MTV)", "MTV"), ItemKind.Expense, Frequency.SemiAnnual, UsualMonth: 1),
        new(new("Property tax", "Emlak vergisi"), ItemKind.Expense, Frequency.SemiAnnual, UsualMonth: 5),
        new(new("Car insurance (kasko)", "Kasko"), ItemKind.Expense, Frequency.Yearly),
        new(new("Compulsory traffic insurance", "Trafik sigortası"), ItemKind.Expense, Frequency.Yearly),
        new(new("Earthquake insurance (DASK)", "DASK"), ItemKind.Expense, Frequency.Yearly),
    ];

    private static readonly ItemTemplate[] UnitedStates =
    [
        new(new("Rent or mortgage", "Kira veya konut kredisi"), ItemKind.Expense, Frequency.Monthly),
        new(new("Electricity", "Elektrik"), ItemKind.Expense, Frequency.Monthly, Utilities),
        new(new("Water", "Su"), ItemKind.Expense, Frequency.Monthly, Utilities),
        new(new("Gas", "Doğalgaz"), ItemKind.Expense, Frequency.Monthly, Utilities),
        new(new("Internet", "İnternet"), ItemKind.Expense, Frequency.Monthly, Utilities),
        new(new("Mobile phone", "Cep telefonu"), ItemKind.Expense, Frequency.Monthly, Utilities),
        new(new("Groceries", "Market"), ItemKind.Expense, Frequency.Monthly),
        new(new("Health insurance", "Sağlık sigortası"), ItemKind.Expense, Frequency.Monthly),
        new(new("Car insurance", "Araç sigortası"), ItemKind.Expense, Frequency.SemiAnnual),
        new(new("Property tax", "Emlak vergisi"), ItemKind.Expense, Frequency.SemiAnnual),
    ];

    private static readonly ItemTemplate[] UnitedKingdom =
    [
        new(new("Rent or mortgage", "Kira veya konut kredisi"), ItemKind.Expense, Frequency.Monthly),
        new(new("Council Tax", "Council Tax (belediye vergisi)"), ItemKind.Expense, Frequency.Monthly),
        new(new("Electricity", "Elektrik"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Gas", "Doğalgaz"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Water", "Su"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Broadband", "İnternet"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Mobile phone", "Cep telefonu"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Groceries", "Market"), ItemKind.Expense, Frequency.Monthly),
        new(new("TV Licence", "TV lisansı"), ItemKind.Expense, Frequency.Yearly),
        new(new("Car insurance", "Araç sigortası"), ItemKind.Expense, Frequency.Yearly),
        new(new("Vehicle tax", "Taşıt vergisi"), ItemKind.Expense, Frequency.Yearly),
    ];

    private static readonly ItemTemplate[] Generic =
    [
        new(new("Rent", "Kira"), ItemKind.Expense, Frequency.Monthly),
        new(new("Electricity", "Elektrik"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Water", "Su"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Gas", "Doğalgaz"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Internet", "İnternet"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Mobile phone", "Cep telefonu"), ItemKind.Expense, Frequency.Monthly, Bills),
        new(new("Groceries", "Market"), ItemKind.Expense, Frequency.Monthly),
        new(new("Car insurance", "Araç sigortası"), ItemKind.Expense, Frequency.Yearly),
    ];
}
