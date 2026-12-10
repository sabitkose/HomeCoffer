using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.App.Theming;
using HomeCoffer.Data;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Reminders;
using HomeCoffer.Platform.Startup;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// The Settings screen: this device's language, format region, opening screen and theme, and the household's period settings
/// and family list. A change of language, region or periods asks the window to build the screens again.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly string _devicePath;
    private readonly Action _reopen;
    private readonly IAutostart? _autostart;
    private readonly bool _loaded;
    private PeriodSettings _period = PeriodSettings.Default;

    public SettingsViewModel(BudgetStore store, string devicePath, Action reopen, IAutostart? autostart = null,
        BackupViewModel? backup = null)
    {
        Backup = backup;
        _autostart = autostart;
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _devicePath = devicePath ?? throw new ArgumentNullException(nameof(devicePath));
        _reopen = reopen ?? throw new ArgumentNullException(nameof(reopen));

        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        Languages = [new("en", "English"), new("tr", "Türkçe")];
        Language = Languages.FirstOrDefault(l => l.Value == language) ?? Languages[0];

        Regions = [new(null, Strings.Settings_RegionSystem), .. CountryCatalog.All().Select(c => new SetupChoice<string?>(c.Code, c.Name))];
        var region = DeviceSettings.LoadRegion(devicePath);
        Region = Regions.FirstOrDefault(r => r.Value == region) ?? Regions[0];

        StartScreens =
        [
            new(Setup.StartScreen.Dashboard, Strings.Nav_Dashboard),
            new(Setup.StartScreen.PaymentTracking, Strings.Nav_PaymentTracking),
            new(Setup.StartScreen.Debts, Strings.Nav_Debts),
            new(Setup.StartScreen.Assets, Strings.Nav_Assets),
        ];
        var start = DeviceSettings.LoadStartScreen(devicePath);
        StartScreen = StartScreens.First(s => s.Value == start);

        Themes =
        [
            new(ThemeChoice.System, Strings.Settings_RegionSystem),
            new(ThemeChoice.Light, Strings.Settings_ThemeLight),
            new(ThemeChoice.Dark, Strings.Settings_ThemeDark),
            new(ThemeChoice.HighContrast, Strings.Settings_ThemeHighContrast),
        ];
        var theme = DeviceSettings.LoadTheme(devicePath);
        Theme = Themes.First(t => t.Value == theme);
        ColorBlind = DeviceSettings.LoadColorBlind(devicePath);

        ReminderDayChoices = DeviceSettings.ReminderDayChoices
            .Select(d => new SetupChoice<int>(d, d.ToString(CultureInfo.CurrentCulture)))
            .ToArray();
        var days = DeviceSettings.LoadReminderDays(devicePath);
        ReminderDays = ReminderDayChoices.First(c => c.Value == days);
        SnapshotReminders =
        [
            new(SnapshotReminder.Monthly, Strings.Settings_SnapshotMonthly),
            new(SnapshotReminder.Quarterly, Strings.Settings_SnapshotQuarterly),
            new(SnapshotReminder.Off, Strings.Settings_Off),
        ];
        var reminder = DeviceSettings.LoadSnapshotReminder(devicePath);
        SnapshotReminderChoice = SnapshotReminders.First(c => c.Value == reminder);
        StartAtLogin = DeviceSettings.LoadStartAtLogin(devicePath);

        MonthStartDays = Enumerable.Range(1, 31).Select(d => new SetupChoice<int>(d, d.ToString(CultureInfo.CurrentCulture))).ToArray();
        Months = Enumerable.Range(1, 12)
            .Select(m => new SetupChoice<int>(m, CultureInfo.CurrentUICulture.DateTimeFormat.GetMonthName(m)))
            .ToArray();
        LoadPeriod();
        Family = NewFamily();
        _loaded = true;
    }

    /// <summary>The encrypted backup section; null where it is not offered (tests).</summary>
    public BackupViewModel? Backup { get; }

    public bool HasBackup => Backup is not null;

    public IReadOnlyList<SetupChoice<string>> Languages { get; }

    [ObservableProperty]
    public partial SetupChoice<string> Language { get; set; }

    /// <summary>"System setting" (null) and every country.</summary>
    public IReadOnlyList<SetupChoice<string?>> Regions { get; }

    [ObservableProperty]
    public partial SetupChoice<string?> Region { get; set; }

    /// <summary>How a date and an amount look now.</summary>
    public string FormatExample { get; } = DisplayText.Format(Strings.Settings_FormatExample,
        DisplayText.Date(new DateOnly(2026, 12, 31)), 1234.5m.ToString("#,0.00", CultureInfo.CurrentCulture),
        CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek));

    public IReadOnlyList<SetupChoice<StartScreen>> StartScreens { get; }

    [ObservableProperty]
    public partial SetupChoice<StartScreen> StartScreen { get; set; }

    public IReadOnlyList<SetupChoice<ThemeChoice>> Themes { get; }

    [ObservableProperty]
    public partial SetupChoice<ThemeChoice> Theme { get; set; }

    [ObservableProperty]
    public partial bool ColorBlind { get; set; }

    public IReadOnlyList<SetupChoice<int>> ReminderDayChoices { get; }

    [ObservableProperty]
    public partial SetupChoice<int> ReminderDays { get; set; }

    public IReadOnlyList<SetupChoice<SnapshotReminder>> SnapshotReminders { get; }

    [ObservableProperty]
    public partial SetupChoice<SnapshotReminder> SnapshotReminderChoice { get; set; }

    /// <summary>False where the app cannot register itself to start with the computer.</summary>
    public bool HasAutostart => _autostart is not null;

    [ObservableProperty]
    public partial bool StartAtLogin { get; set; }

    public IReadOnlyList<SetupChoice<int>> MonthStartDays { get; }

    public IReadOnlyList<SetupChoice<int>> Months { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPeriodChanged))]
    public partial SetupChoice<int> MonthStartDay { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPeriodChanged))]
    public partial SetupChoice<int> YearStartMonth { get; set; }

    /// <summary>True while the picked periods differ from the stored ones: the warning and its buttons show.</summary>
    public bool IsPeriodChanged => Period != _period;

    [ObservableProperty]
    public partial FamilyEditorViewModel Family { get; private set; }

    private PeriodSettings Period => new(MonthStartDay?.Value ?? _period.MonthStartDay, YearStartMonth?.Value ?? _period.YearStartMonth);

    /// <summary>Reads the stored household settings again, keeping what is being edited.</summary>
    public void Refresh()
    {
        if (!IsPeriodChanged)
        {
            LoadPeriod();
        }

        if (!Family.HasEdits)
        {
            Family = NewFamily();
        }
    }

    partial void OnLanguageChanged(SetupChoice<string> value)
    {
        if (_loaded && value is not null)
        {
            DeviceSettings.SaveLanguage(_devicePath, value.Value);
            _reopen();
        }
    }

    partial void OnRegionChanged(SetupChoice<string?> value)
    {
        if (_loaded && value is not null)
        {
            DeviceSettings.SaveRegion(_devicePath, value.Value);
            _reopen();
        }
    }

    partial void OnStartScreenChanged(SetupChoice<StartScreen> value)
    {
        if (_loaded && value is not null)
        {
            DeviceSettings.SaveStartScreen(_devicePath, value.Value);
        }
    }

    partial void OnThemeChanged(SetupChoice<ThemeChoice> value)
    {
        if (_loaded && value is not null)
        {
            DeviceSettings.SaveTheme(_devicePath, value.Value);
            AppTheme.Apply(value.Value, ColorBlind);
        }
    }

    partial void OnColorBlindChanged(bool value)
    {
        if (_loaded)
        {
            DeviceSettings.SaveColorBlind(_devicePath, value);
            AppTheme.Apply(Theme.Value, value);
        }
    }

    partial void OnReminderDaysChanged(SetupChoice<int> value)
    {
        if (_loaded && value is not null)
        {
            DeviceSettings.SaveReminderDays(_devicePath, value.Value);
            _reopen(); // the dashboard's upcoming box uses the same number of days
        }
    }

    partial void OnSnapshotReminderChoiceChanged(SetupChoice<SnapshotReminder> value)
    {
        if (_loaded && value is not null)
        {
            DeviceSettings.SaveSnapshotReminder(_devicePath, value.Value);
        }
    }

    partial void OnStartAtLoginChanged(bool value)
    {
        if (_loaded)
        {
            DeviceSettings.SaveStartAtLogin(_devicePath, value);
            Autostart.Apply(_autostart, value);
        }
    }

    [RelayCommand]
    private void ApplyPeriod()
    {
        if (!IsPeriodChanged)
        {
            return;
        }

        _store.SavePeriodSettings(Period);
        _period = Period;
        OnPropertyChanged(nameof(IsPeriodChanged));
        _reopen();
    }

    [RelayCommand]
    private void RevertPeriod() => LoadPeriod();

    private void LoadPeriod()
    {
        _period = _store.LoadPeriodSettings();
        MonthStartDay = MonthStartDays[_period.MonthStartDay - 1];
        YearStartMonth = Months[_period.YearStartMonth - 1];
        OnPropertyChanged(nameof(IsPeriodChanged));
    }

    private FamilyEditorViewModel NewFamily() => new(_store, _ => Family = NewFamily());
}
