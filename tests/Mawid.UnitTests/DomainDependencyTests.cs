using System.Reflection;
using Shouldly;
using Xunit;

namespace Mawid.UnitTests;

public class DomainDependencyTests
{
    [Fact]
    public void Domain_does_not_depend_on_database_or_web_libraries()
    {
        var references = Assembly.Load("Mawid.Domain").GetReferencedAssemblies().Select(a => a.Name!);

        references.ShouldNotContain(name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            || name.StartsWith("Npgsql", StringComparison.Ordinal));
    }
}
