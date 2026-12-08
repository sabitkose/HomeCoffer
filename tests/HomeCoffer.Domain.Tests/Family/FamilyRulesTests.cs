using HomeCoffer.Domain.Family;

namespace HomeCoffer.Domain.Tests.Family;

public sealed class FamilyRulesTests
{
    [Fact]
    public void Names_are_required_and_distinct_ignoring_case_and_spaces()
    {
        Assert.Null(FamilyRules.Problem(["Mum", "Dad"]));
        Assert.Null(FamilyRules.Problem([]));
        Assert.Equal(FamilyListProblem.NameRequired, FamilyRules.Problem(["Mum", "  "]));
        Assert.Equal(FamilyListProblem.NameTaken, FamilyRules.Problem(["Ali", " ali"]));
    }

    [Fact]
    public void A_member_name_is_trimmed()
    {
        Assert.Equal("Mum", new FamilyMember(FamilyMemberId.New(), " Mum ").Name);
        Assert.Throws<ArgumentException>(() => new FamilyMember(FamilyMemberId.New(), " "));
    }
}
