using Xunit;

namespace Architecture.Tests;

/// <summary>Each bounded context supplies its own compiled domain and application types.</summary>
public sealed class AssemblyBoundaryTests
{
    private static readonly string[] InfrastructureAssemblies =
    [
        "SaleProducts.Infrastructure",
        "SaleOrders.Infrastructure",
        "InventoryControl.Infrastructure",
        "Procurement.Infrastructure"
    ];

    private static readonly string[] PersistenceAndTransportAssemblies =
    [
        "Dapper", "Microsoft.EntityFrameworkCore", "Npgsql", "Wolverine", "RabbitMQ.Client", "Confluent.Kafka"
    ];

    [Theory]
    [InlineData(typeof(DomainAssemblyAnchor))]
    [InlineData(typeof(ApplicationAssemblyAnchor))]
    public void Given_an_inner_layer_when_reading_its_direct_references_then_it_has_no_infrastructure_dependency(Type anchor)
    {
        var source = anchor.Assembly;
        var forbidden = source.GetReferencedAssemblies()
            .Where(reference => InfrastructureAssemblies.Contains(reference.Name, StringComparer.OrdinalIgnoreCase)
                || PersistenceAndTransportAssemblies.Any(family =>
                    string.Equals(reference.Name, family, StringComparison.OrdinalIgnoreCase)
                    || reference.Name!.StartsWith(family + ".", StringComparison.OrdinalIgnoreCase)))
            .Select(reference => reference.FullName)
            .ToArray();

        Assert.True(forbidden.Length == 0,
            $"{source.GetName().Name} directly references forbidden assemblies: {string.Join(", ", forbidden)}");
    }
}
