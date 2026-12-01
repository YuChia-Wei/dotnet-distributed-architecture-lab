using System.Text.Json;
using System.Text.Json.Nodes;
using ArchPrecept.Contracts.Messaging;
using Lab.BoundedContextContracts.Products.IntegrationEvents;

namespace SaleProducts.Tests;

public sealed class ProductIntegrationEventSerializationTests
{
    [Fact]
    public void Given_new_product_events_when_created_then_they_record_the_current_utc_time()
    {
        var orderId = Guid.NewGuid();
        List<ProductItem> products = [new(Guid.NewGuid(), 3)];
        var before = DateTime.UtcNow;

        IIntegrationEvent[] events = [
            new ProductStockDeducted(orderId, products),
            new ProductStockDeductionFailed(orderId, "Insufficient stock", products)
        ];

        var after = DateTime.UtcNow;
        Assert.All(events, message =>
        {
            Assert.Equal(DateTimeKind.Utc, message.OccurredOn.Kind);
            Assert.InRange(message.OccurredOn, before, after);
        });
    }

    [Theory]
    [InlineData(typeof(ProductStockDeducted), false)]
    [InlineData(typeof(ProductStockDeducted), true)]
    [InlineData(typeof(ProductStockDeductionFailed), false)]
    [InlineData(typeof(ProductStockDeductionFailed), true)]
    public void Given_stored_product_events_when_replayed_then_all_original_fields_survive(Type type, bool legacyDefault)
    {
        var occurredOn = legacyDefault ? default : new DateTime(2025, 4, 7, 11, 23, 45, DateTimeKind.Utc).AddTicks(1234567);
        var payload = JsonSerializer.SerializeToNode(new
        {
            OrderId = Guid.NewGuid(),
            Products = new[] { new ProductItem(Guid.NewGuid(), 3) },
            OccurredOn = occurredOn
        })!.AsObject();
        if (type == typeof(ProductStockDeductionFailed)) payload["Reason"] = "Insufficient stock";

        var restored = (IIntegrationEvent)payload.Deserialize(type)!;
        var serialized = JsonSerializer.SerializeToNode(restored, type);

        Assert.Equal(occurredOn, restored.OccurredOn);
        Assert.Equal(occurredOn.Kind, restored.OccurredOn.Kind);
        Assert.True(JsonNode.DeepEquals(payload, serialized));
    }
}
