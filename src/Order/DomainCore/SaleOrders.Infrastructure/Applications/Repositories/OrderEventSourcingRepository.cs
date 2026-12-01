using System.Data;
using System.Text.Json;
using ArchPrecept.Contracts.Domain;
using Dapper;
using SaleOrders.Applications.Repositories;
using SaleOrders.Domains;
using SaleOrders.Domains.DomainEvents;

namespace SaleOrders.Infrastructure.Applications.Repositories;

public sealed class OrderEventSourcingRepository(IDbConnection connection, IOrderEventCommitter committer)
    : IOrderDomainRepository
{
    private static readonly JsonSerializerOptions _jsonSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Dictionary<string, Type> _eventTypeMap = new()
    {
        {
            nameof(OrderPlacedDomainEvent), typeof(OrderPlacedDomainEvent)
        },
        {
            nameof(OrderCancelledDomainEvent), typeof(OrderCancelledDomainEvent)
        },
        {
            nameof(OrderShippedDomainEvent), typeof(OrderShippedDomainEvent)
        },
        {
            nameof(OrderDeliveredDomainEvent), typeof(OrderDeliveredDomainEvent)
        }
    };

    public async Task<Order?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT EventType, Data FROM OrderEvents WHERE StreamId = @StreamId ORDER BY Version";
        var eventsData = await connection.QueryAsync<(string EventType, string Data)>(
            new CommandDefinition(sql, new { StreamId = id }, cancellationToken: cancellationToken));

        var eventTuples = eventsData.ToList();
        if (!eventTuples.Any())
        {
            return null;
        }

        var domainEvents = eventTuples.Select(e =>
        {
            var eventType = _eventTypeMap[e.EventType];
            var domainEvent = (IDomainEvent)JsonSerializer.Deserialize(e.Data, eventType, _jsonSerializerOptions)!;
            return domainEvent;
        }).ToList();

        var order = new Order(domainEvents);

        return order;
    }

    public Task SaveAsync(Order order, CancellationToken cancellationToken = default)
        => committer.CommitAsync(order, [], cancellationToken);
}
