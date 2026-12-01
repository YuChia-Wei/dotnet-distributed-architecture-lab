using System.Text.Json;
using System.Text.Json.Nodes;
using ArchPrecept.Contracts.Domain;
using InventoryControl.Domains.DomainEvents;

namespace InventoryControl.Tests;

public sealed class InventoryDomainEventSerializationTests
{
    [Theory]
    [InlineData(typeof(StockDecreased), "DecreasedQuantity")]
    [InlineData(typeof(StockIncreased), "IncreasedQuantity")]
    [InlineData(typeof(StockReturned), "ReturnedQuantity")]
    public void Given_a_stored_stock_event_when_replayed_then_its_id_time_and_quantity_are_preserved(
        Type type, string quantityProperty)
    {
        var eventId = Guid.NewGuid();
        var occurredOn = new DateTime(2025, 4, 7, 11, 23, 45, DateTimeKind.Utc).AddTicks(1234567);
        var payload = JsonSerializer.SerializeToNode(new
        {
            EventId = eventId,
            OccurredOn = occurredOn,
            InventoryItemId = Guid.NewGuid(),
            ProductId = Guid.NewGuid(),
            CurrentStock = 18
        })!.AsObject();
        payload[quantityProperty] = 3;

        var restored = (IDomainEvent)payload.Deserialize(type)!;
        var serialized = JsonSerializer.SerializeToNode(restored, type);

        Assert.Equal(eventId, restored.EventId);
        Assert.Equal(occurredOn, restored.OccurredOn);
        Assert.Equal(DateTimeKind.Utc, restored.OccurredOn.Kind);
        Assert.True(JsonNode.DeepEquals(payload, serialized));
    }
}
