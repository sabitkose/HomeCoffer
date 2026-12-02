namespace HomeCoffer.Domain.Tests;

public class ProjectSetupTests
{
    [Fact]
    public void Domain_assembly_has_no_references_to_other_solution_projects()
    {
        var references = typeof(DomainAssembly).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n is not null && n.StartsWith("HomeCoffer", StringComparison.Ordinal));

        Assert.Empty(references);
    }
}
