using System.Reflection;
using TensorSpace.Core.Data;

namespace TensorSpace.Core.Tests.Architecture;

public class CoreBoundaryTests
{
    private static readonly string[] DisallowedReferenceNameFragments =
    [
        "Aetherion",
        "AspNetCore",
        "EntityFramework",
        "Microsoft.Data",
        "Npgsql",
        "System.Data",
        "SQLite",
    ];

    [Fact]
    public void CoreAssembly_DoesNotReferenceDisallowedDomains()
    {
        Assembly coreAssembly = typeof(SampledSeries).Assembly;
        string[] references = coreAssembly.GetReferencedAssemblies().Select(static x => x.Name ?? string.Empty).ToArray();

        List<string> violations = references
            .Where(reference => DisallowedReferenceNameFragments.Any(fragment => reference.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(violations);
    }
}
