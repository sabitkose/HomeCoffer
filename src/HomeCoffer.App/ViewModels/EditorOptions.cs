using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

// Entries of the item dialog's lists. ToString gives the label, so combo boxes need no item template.

public sealed record KindOption(ItemKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record FrequencyOption(Frequency Frequency, string Label)
{
    public override string ToString() => Label;
}

public sealed record MonthOption(int Month, string Label)
{
    public override string ToString() => Label;
}

public sealed record DueOption(DueKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record EndOption(EndKind Kind, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A group to put the item in; <see cref="Id"/> null with <see cref="IsNew"/> false means no group.</summary>
public sealed record GroupOption(GroupId? Id, string Label, bool IsNew)
{
    public override string ToString() => Label;

    public bool SameChoice(GroupOption? other) => other is not null && other.Id == Id && other.IsNew == IsNew;
}

public sealed record LoanFrequencyOption(LoanFrequency Frequency, string Label)
{
    public override string ToString() => Label;
}

public sealed record PrepaymentModeOption(PrepaymentMode Mode, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A planned instalment a plan change can start from.</summary>
public sealed record InstalmentOption(DateOnly Date, string Label)
{
    public override string ToString() => Label;
}

public sealed record AssetKindOption(AssetKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record MetalOption(Metal Metal, string Label)
{
    public override string ToString() => Label;
}

public sealed record MetalFormOption(MetalForm Form, string Label)
{
    public override string ToString() => Label;
}

public sealed record WeightUnitOption(WeightUnit Unit, string Label)
{
    public override string ToString() => Label;
}

public sealed record RateDirectionOption(RateDirection Direction, string Label)
{
    public override string ToString() => Label;
}
