using System.Data;
using System.Text.Json;
using Dapper;
using Lab.BoundedContextContracts.Orders.IntegrationEvents;
using ArchPrecept.Contracts.Application;
using ArchPrecept.Contracts.Domain;
using Npgsql;
using NSubstitute;
using SaleOrders.Domains;
using SaleOrders.Domains.DomainEvents;
using SaleOrders.Infrastructure.Applications.Repositories;

namespace SaleOrders.Tests;

public sealed class OrderEventSourcingRepositoryTests
{
    private const string ConnectionVariable = "ORDERS_TEST_POSTGRES_CONNECTION_STRING";
    private static readonly Guid OrderId = Guid.Parse("fd633734-b094-4306-a11d-37e1136f2aae");

    public static bool PostgresEnabled =>
        string.Equals(Environment.GetEnvironmentVariable("RUN_EXTERNAL_INTEGRATION_TESTS"), "true",
            StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable));

    [Fact(SkipUnless = nameof(PostgresEnabled), Skip = "Set RUN_EXTERNAL_INTEGRATION_TESTS=true and ORDERS_TEST_POSTGRES_CONNECTION_STRING.")]
    [Trait("Category", "ExternalIntegration")]
    public async Task Given_a_stored_order_when_two_writers_ship_it_then_only_the_current_revision_commits()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        CommandDefinition Sql(string sql, object? parameters = null) =>
            new(sql, parameters, cancellationToken: cancellationToken);

        await using var db = new NpgsqlConnection(Environment.GetEnvironmentVariable(ConnectionVariable));
        await db.OpenAsync(cancellationToken);
        var schema = $"orders_es_test_{Guid.NewGuid():N}";
        // Complete schema creation before honoring cancellation so cleanup always knows what it owns.
        await db.ExecuteAsync($"CREATE SCHEMA {schema}");
        try
        {
            // Given two writers rehydrate the same historical order at revision 1.
            await db.ExecuteAsync(Sql($"SET search_path TO {schema}"));
            var ddl = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema", "orders.sql"), cancellationToken);
            await db.ExecuteAsync(Sql(ddl));
            await GivenStoredOrder(db, cancellationToken);

            var dispatcher = Substitute.For<IDomainEventDispatcher>();
            var committer = new OrderEventCommitter(db, dispatcher);
            var repository = new OrderEventSourcingRepository(db, committer);
            var order = Assert.IsType<Order>(await repository.FindByIdAsync(OrderId, cancellationToken));
            var stale = Assert.IsType<Order>(await repository.FindByIdAsync(OrderId, cancellationToken));
            Assert.Equal(OrderId, order.Id);
            Assert.Equal(OrderStatus.Placed, order.Status);
            Assert.Equal(new DateTime(2025, 4, 3, 12, 30, 0, DateTimeKind.Utc), order.OrderDate);
            Assert.Equal(24.50m, order.TotalAmount);
            Assert.Equal(Guid.Parse("2bb06b24-cc97-4731-ba57-27f8a0f0fe50"), order.ProductId);
            Assert.Equal("Legacy parcel", order.ProductName);
            Assert.Equal(2, order.Quantity);
            Assert.Equal(1, order.Version);
            Assert.Empty(order.DomainEvents);

            // When both writers submit a shipment, the first append advances the stream.
            var shippedAt = new DateTimeOffset(2025, 4, 5, 9, 15, 0, TimeSpan.Zero);
            Assert.True(order.Ship("carrier accepted", shippedAt));
            var shipped = Assert.IsType<OrderShippedDomainEvent>(Assert.Single(order.DomainEvents));
            var notification = new OrderShipped(OrderId, shipped.Reason, shipped.OccurredOn);
            await committer.CommitAsync(order, [notification], cancellationToken);

            Assert.True(stale.Ship("stale attempt", shippedAt.AddMinutes(1)));
            var rejected = Assert.Single(stale.DomainEvents);
            // Then the stale append is rejected and only the first shipment is persisted and dispatched.
            await Assert.ThrowsAsync<DBConcurrencyException>(() =>
                committer.CommitAsync(stale, [notification], cancellationToken));

            Assert.Equal(2, order.Version);
            Assert.Empty(order.DomainEvents);
            Assert.Equal(1, stale.Version);
            Assert.Same(rejected, Assert.Single(stale.DomainEvents));
            await dispatcher.Received(1).DispatchAsync(Arg.Any<IEnumerable<IDomainEvent>>(), Arg.Any<CancellationToken>());
            await dispatcher.Received(1).DispatchAsync(
                Arg.Is<IEnumerable<IDomainEvent>>(events => ReferenceEquals(events.Single(), shipped)), cancellationToken);

            var eventTypes = await db.QueryAsync<string>(Sql("SELECT EventType FROM OrderEvents ORDER BY Version"));
            Assert.Equal(new[] { "OrderPlacedDomainEvent", "OrderShippedDomainEvent" }, eventTypes);
            var payload = await db.QuerySingleAsync<string>(Sql("SELECT Data::text FROM OrderEvents WHERE Version = 2"));
            using var json = JsonDocument.Parse(payload);
            Assert.Equal(shipped.EventId, json.RootElement.GetProperty("EventId").GetGuid());
            Assert.Equal(OrderId, json.RootElement.GetProperty("OrderId").GetGuid());
            Assert.Equal("carrier accepted", json.RootElement.GetProperty("Reason").GetString());
            Assert.Equal(shippedAt.UtcDateTime, json.RootElement.GetProperty("OccurredOn").GetDateTime());
            Assert.Equal("OrderShipped", await db.QuerySingleAsync<string>(Sql(
                "SELECT MessageType FROM OrderIntegrationOutbox WHERE AggregateId = @OrderId", new { OrderId })));

            var reloaded = Assert.IsType<Order>(await repository.FindByIdAsync(OrderId, cancellationToken));
            Assert.Equal(OrderStatus.Shipped, reloaded.Status);
            Assert.Equal(2, reloaded.Version);
            Assert.Empty(reloaded.DomainEvents);
        }
        finally
        {
            await db.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }

    // Fixed wire representation from before the change, independent of the current event serializer.
    private static Task GivenStoredOrder(NpgsqlConnection db, CancellationToken cancellationToken) => db.ExecuteAsync(new CommandDefinition("""
        INSERT INTO OrderEvents (StreamId, Version, EventType, Data, Timestamp)
        VALUES (@OrderId, 1, 'OrderPlacedDomainEvent', '{
            "OrderId":"fd633734-b094-4306-a11d-37e1136f2aae",
            "OrderDate":"2025-04-03T12:30:00Z",
            "TotalAmount":24.50,
            "ProductId":"2bb06b24-cc97-4731-ba57-27f8a0f0fe50",
            "ProductName":"Legacy parcel",
            "Quantity":2,
            "OccurredOn":"2025-04-03T12:30:01Z",
            "EventId":"7eb13e16-7fbd-47cc-88b3-e85fd3435890"
        }'::jsonb, '2025-04-03T12:30:01Z')
        """, new { OrderId }, cancellationToken: cancellationToken));
}
