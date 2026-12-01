using System.Data;
using System.Text.Json;
using ArchPrecept.Contracts.Application;
using ArchPrecept.Contracts.Domain.EventSourcing;
using ArchPrecept.Contracts.Messaging;
using Dapper;
using SaleOrders.Applications.Repositories;
using SaleOrders.Domains;

namespace SaleOrders.Infrastructure.Applications.Repositories;

internal sealed class OrderEventCommitter(IDbConnection connection, IDomainEventDispatcher dispatcher) : IOrderEventCommitter
{
    public async Task CommitAsync(
        Order order,
        IReadOnlyCollection<IIntegrationEvent> integrationEvents,
        CancellationToken cancellationToken)
    {
        IESAggregateRoot<Guid> stream = order;
        // Keep the committed events for dispatch after the aggregate clears its pending buffer.
        var events = stream.DomainEvents.ToList();
        if (!events.Any())
        {
            return;
        }

        // Ensure the connection is open before starting a transaction.
        // Dapper will auto-open/close around its own commands when the connection is closed,
        // but ADO.NET requires an explicitly open connection for BeginTransaction().
        if (connection.State != ConnectionState.Open)
        {
            connection.Open();
        }

        const string versionSql = "SELECT MAX(Version) FROM OrderEvents WHERE StreamId = @StreamId";
        var dbVersion = await connection.ExecuteScalarAsync<int?>(versionSql, new
        {
            StreamId = order.Id
        });
        var currentDbVersion = dbVersion ?? 0;

        if (stream.Version != currentDbVersion)
        {
            throw new DBConcurrencyException(
                $"Concurrency conflict for Order {order.Id}. Expected version {stream.Version}, but database version is {currentDbVersion}.");
        }

        using var transaction = connection.BeginTransaction();

        var nextVersion = stream.Version;
        try
        {
            foreach (var @event in events)
            {
                nextVersion++;
                var eventType = @event.GetType().Name;
                var data = JsonSerializer.Serialize(@event, @event.GetType());

                const string insertSql = @"
                INSERT INTO OrderEvents (StreamId, Version, EventType, Data, Timestamp)
                VALUES (@StreamId, @Version, @EventType, @Data::jsonb, @Timestamp)";

                await connection.ExecuteAsync(insertSql, new
                {
                    StreamId = order.Id,
                    Version = nextVersion,
                    EventType = eventType,
                    Data = data,
                    Timestamp = DateTime.UtcNow
                }, transaction);
            }

            foreach (var integrationEvent in integrationEvents)
            {
                const string outboxSql = @"
                INSERT INTO OrderIntegrationOutbox (Id, AggregateId, MessageType, Data, OccurredOn)
                VALUES (@Id, @AggregateId, @MessageType, @Data::jsonb, @OccurredOn)";

                await connection.ExecuteAsync(outboxSql, new
                {
                    Id = Guid.CreateVersion7(),
                    AggregateId = order.Id,
                    MessageType = integrationEvent.GetType().Name,
                    Data = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType()),
                    integrationEvent.OccurredOn
                }, transaction);
            }

            const string readModelSql = @"
            INSERT INTO Orders (Id, OrderDate, TotalAmount, ProductId, ProductName, Quantity)
            VALUES (@Id, @OrderDate, @TotalAmount, @ProductId, @ProductName, @Quantity)
            ON CONFLICT (Id) DO UPDATE
            SET OrderDate = EXCLUDED.OrderDate,
                TotalAmount = EXCLUDED.TotalAmount,
                ProductId = EXCLUDED.ProductId,
                ProductName = EXCLUDED.ProductName,
                Quantity = EXCLUDED.Quantity";

            await connection.ExecuteAsync(
                readModelSql,
                new
                {
                    order.Id,
                    order.OrderDate,
                    order.TotalAmount,
                    order.ProductId,
                    order.ProductName,
                    order.Quantity
                },
                transaction);

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }

        stream.MarkChangesAsCommitted(nextVersion);
        await dispatcher.DispatchAsync(events, cancellationToken);
    }
}
