namespace HomeCoffer.Domain.Family;

public readonly record struct FamilyMemberId(Guid Value)
{
    public static FamilyMemberId New() => new(Guid.NewGuid());
}

/// <summary>A person in the household's shared list (e.g. Mum, Dad, Ali): a label for owners, not a user account.</summary>
public sealed record FamilyMember
{
    public FamilyMember(FamilyMemberId Id, string Name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        this.Id = Id;
        this.Name = Name.Trim();
    }

    public FamilyMemberId Id { get; }

    public string Name { get; }
}

public enum FamilyListProblem
{
    /// <summary>A name is empty.</summary>
    NameRequired,

    /// <summary>Two members have the same name (ignoring case).</summary>
    NameTaken,
}

public static class FamilyRules
{
    /// <summary>The first problem of a family list as edited, or null when it can be saved.</summary>
    public static FamilyListProblem? Problem(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var trimmed = names.Select(n => n?.Trim() ?? "").ToArray();
        if (trimmed.Any(n => n.Length == 0))
        {
            return FamilyListProblem.NameRequired;
        }

        return trimmed.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() != trimmed.Length ? FamilyListProblem.NameTaken : null;
    }
}
