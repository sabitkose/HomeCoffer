namespace HomeCoffer.App.Theming;

/// <summary>The looks a colour can be drawn in.</summary>
public enum ThemeLook
{
    Light,
    Dark,
    HighContrast,
}

/// <summary>One named colour in every look.</summary>
public sealed record ThemeColor(string Light, string Dark, string HighContrast)
{
    public string In(ThemeLook look) => look switch
    {
        ThemeLook.Dark => Dark,
        ThemeLook.HighContrast => HighContrast,
        _ => Light,
    };
}

/// <summary>
/// Every colour the app draws. Views refer to them by name (<c>{DynamicResource TextBrush}</c>); the chart asks
/// <see cref="Hex"/>. The colour-blind palette replaces green with blue and red with orange in every look.
/// </summary>
public static class ThemePalette
{
    public static IReadOnlyDictionary<string, ThemeColor> Colors { get; } = new Dictionary<string, ThemeColor>
    {
        // surfaces
        ["AppBackground"] = new("#F4F5F7", "#14161A", "#000000"),
        ["Surface"] = new("#FFFFFF", "#1E2126", "#000000"),
        ["SurfaceSubtle"] = new("#F9FAFB", "#25292F", "#000000"),
        ["SurfaceMuted"] = new("#F3F4F6", "#2B3038", "#1A1A1A"),
        ["SurfaceTint"] = new("#EEF2F7", "#2B3038", "#1A1A1A"),
        ["SurfaceStrong"] = new("#E5E9F0", "#353B45", "#262626"),
        ["Track"] = new("#E5E7EB", "#3A404A", "#333333"),
        ["Overlay"] = new("#73111827", "#B3000000", "#CC000000"),

        // borders
        ["Border"] = new("#E5E7EB", "#374151", "#FFFFFF"),
        ["BorderSubtle"] = new("#EEF0F2", "#2C323B", "#BFBFBF"),
        ["BorderMedium"] = new("#D8DEE7", "#3F4753", "#FFFFFF"),
        ["BorderStrong"] = new("#C3CCD9", "#55606F", "#FFFFFF"),
        ["DialogBorder"] = new("#00000000", "#374151", "#FFFFFF"),

        // text
        ["Text"] = new("#111827", "#F3F4F6", "#FFFFFF"),
        ["TextBody"] = new("#1F2937", "#E5E7EB", "#FFFFFF"),
        ["TextLabel"] = new("#374151", "#D1D5DB", "#FFFFFF"),
        ["TextMuted"] = new("#4B5563", "#B6BDC8", "#FFFFFF"),
        ["TextHint"] = new("#6B7280", "#9CA3AF", "#E0E0E0"),
        ["Accent"] = new("#1E3A5F", "#93C5FD", "#FFFF00"),
        ["Danger"] = new("#B91C1C", "#FCA5A5", "#FF8080"),
        ["Success"] = new("#15803D", "#86EFAC", "#3FFF7F"),
        ["Warning"] = new("#92400E", "#FCD34D", "#FFD700"),
        ["Adverse"] = new("#B45309", "#FBBF24", "#FFB000"),

        // filled buttons and badges, and the text on them
        ["AccentFill"] = new("#1E3A5F", "#2F5F9E", "#FFFF00"),
        ["DangerFill"] = new("#B91C1C", "#B91C1C", "#FF8080"),
        ["SuccessFill"] = new("#15803D", "#15803D", "#3FFF7F"),
        ["PotentialFill"] = new("#1D4ED8", "#1D4ED8", "#66B3FF"),
        ["OnFill"] = new("#FFFFFF", "#FFFFFF", "#000000"),

        // banners
        ["InfoBackground"] = new("#EFF6FF", "#172554", "#000000"),
        ["InfoBorder"] = new("#93C5FD", "#1D4ED8", "#66B3FF"),
        ["InfoText"] = new("#1E3A8A", "#BFDBFE", "#FFFFFF"),
        ["OkBackground"] = new("#F0FDF4", "#052E16", "#000000"),
        ["OkBorder"] = new("#86EFAC", "#166534", "#3FFF7F"),
        ["OkText"] = new("#14532D", "#BBF7D0", "#FFFFFF"),
        ["ErrorBackground"] = new("#FEF2F2", "#450A0A", "#000000"),
        ["ErrorBorder"] = new("#FCA5A5", "#991B1B", "#FF8080"),
        ["ErrorText"] = new("#7F1D1D", "#FECACA", "#FFFFFF"),
        ["WarnBackground"] = new("#FFF7ED", "#431407", "#000000"),
        ["WarnBorder"] = new("#FDBA74", "#9A3412", "#FFB000"),
        ["WarnText"] = new("#7C2D12", "#FED7AA", "#FFFFFF"),
        ["NoticeBackground"] = new("#FEF3C7", "#3B2A06", "#000000"),
        ["NoticeBorder"] = new("#FCD34D", "#A16207", "#FFD700"),
        ["NoticeText"] = new("#78350F", "#FDE68A", "#FFFFFF"),

        // payment states
        ["PlannedBackground"] = new("#FEF9C3", "#3F3208", "#2B2B00"),
        ["PlannedBorder"] = new("#EAB308", "#CA8A04", "#FFFF00"),
        ["PlannedText"] = new("#713F12", "#FEF08A", "#FFFF00"),
        ["RealizedBackground"] = new("#DCFCE7", "#0B3A1E", "#002B0F"),
        ["RealizedBorder"] = new("#22C55E", "#22C55E", "#3FFF7F"),
        ["RealizedText"] = new("#14532D", "#BBF7D0", "#3FFF7F"),
        ["OverdueBackground"] = new("#FEE2E2", "#4C1111", "#4A0000"),
        ["OverdueBorder"] = new("#EF4444", "#EF4444", "#FF8080"),
        ["OverdueText"] = new("#7F1D1D", "#FECACA", "#FF9E9E"),

        // chart
        ["ChartGross"] = new("#2F7D9E", "#67C1E0", "#66E0FF"),
        ["ChartNet"] = new("#1E3A5F", "#93C5FD", "#FFFFFF"),
        ["ChartDebt"] = new("#B91C1C", "#F87171", "#FF8080"),
        ["ChartLiquid"] = new("#15803D", "#4ADE80", "#3FFF7F"),
        ["ChartGoal"] = new("#B45309", "#FBBF24", "#FFB000"),
        ["Chart1"] = new("#1E3A5F", "#93C5FD", "#FFFFFF"),
        ["Chart2"] = new("#B45309", "#FBBF24", "#FFFF00"),
        ["Chart3"] = new("#15803D", "#4ADE80", "#3FFF7F"),
        ["Chart4"] = new("#7C3AED", "#C4B5FD", "#D9B3FF"),
        ["Chart5"] = new("#BE185D", "#F9A8D4", "#FF80C0"),
        ["Chart6"] = new("#0E7490", "#67E8F9", "#66E0FF"),
        ["Chart7"] = new("#4D7C0F", "#BEF264", "#CCFF33"),
        ["Chart8"] = new("#9F1239", "#FDA4AF", "#FF8080"),
    };

    private static readonly Dictionary<string, ThemeColor> ColorBlindColors = new()
    {
        ["Success"] = new("#1D4ED8", "#93C5FD", "#66B3FF"),
        ["SuccessFill"] = new("#1D4ED8", "#1D4ED8", "#66B3FF"),
        ["OkBackground"] = new("#EFF6FF", "#172554", "#000000"),
        ["OkBorder"] = new("#93C5FD", "#1D4ED8", "#66B3FF"),
        ["OkText"] = new("#1E3A8A", "#BFDBFE", "#FFFFFF"),
        ["RealizedBackground"] = new("#DBEAFE", "#0F2A52", "#001F40"),
        ["RealizedBorder"] = new("#2563EB", "#60A5FA", "#66B3FF"),
        ["RealizedText"] = new("#1E3A8A", "#DBEAFE", "#8CC8FF"),
        ["Danger"] = new("#A63D00", "#FDBA74", "#FF9933"),
        ["DangerFill"] = new("#A63D00", "#A63D00", "#FF9933"),
        ["ErrorBackground"] = new("#FFF1E6", "#431A05", "#000000"),
        ["ErrorBorder"] = new("#F59E52", "#C2500A", "#FF9933"),
        ["ErrorText"] = new("#7A2E00", "#FED7AA", "#FFFFFF"),
        ["OverdueBackground"] = new("#FFE0C2", "#4A2205", "#3D1F00"),
        ["OverdueBorder"] = new("#D55E00", "#F97316", "#FF9933"),
        ["OverdueText"] = new("#7A2E00", "#FED7AA", "#FFB366"),
        ["ChartDebt"] = new("#D55E00", "#FB923C", "#FF9933"),
        ["ChartLiquid"] = new("#0072B2", "#56B4E9", "#66B3FF"),
        ["Chart3"] = new("#009E73", "#34D399", "#33FFCC"),
        ["Chart7"] = new("#666666", "#D1D5DB", "#BFBFBF"),
        ["Chart8"] = new("#D55E00", "#FB923C", "#FF9933"),
    };

    /// <summary>The colour called <paramref name="name"/> as a hex string.</summary>
    public static string Hex(string name, ThemeLook look, bool colorBlind) =>
        (colorBlind && ColorBlindColors.TryGetValue(name, out var other) ? other : Colors[name]).In(look);
}
