using System.Text.Json;
using System.Text.Json.Nodes;
using ArchPrecept.Contracts.Application.Messaging;
using ArchPrecept.Contracts.Messaging;
using Lab.BoundedContextContracts.Procurement.IntegrationEvents;
using NSubstitute;
using Procurement.Infrastructure;
using Wolverine;

namespace Procurement.Tests;

public sealed class GoodsReceivedContractTests
{
    [Fact]
    public void Given_a_stored_v1_receipt_when_replayed_then_the_wire_fields_and_occurrence_are_preserved()
    {
        const string stored = """
            {
              "receiptId": "16ab0e8b-57df-4c36-9de7-7de0a07ec061",
              "purchaseOrderId": "1508b29c-750d-47c6-9f60-957a61fd1908",
              "productId": "6ce2681d-b22e-42c7-933b-49aeb4da9791",
              "quantity": 4,
              "receivedAt": "2026-11-27T16:42:02+08:00"
            }
            """;

        var restored = JsonSerializer.Deserialize<GoodsReceived>(stored)!;
        var serialized = JsonSerializer.SerializeToNode(restored);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(stored), serialized));
        IIntegrationEvent integrationEvent = restored;
        Assert.Equal(new DateTime(2026, 11, 27, 8, 42, 2, DateTimeKind.Utc), integrationEvent.OccurredOn);
        Assert.Equal(DateTimeKind.Utc, integrationEvent.OccurredOn.Kind);
    }

    [Fact]
    public async Task Given_a_receipt_when_publication_is_retried_then_wolverine_keeps_the_outbox_identity()
    {
        var message = new GoodsReceived(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 3, DateTimeOffset.UtcNow);
        var delivery = new IntegrationMessageDelivery(message.ReceiptId, message.ProductId.ToString("N"));
        var options = new List<DeliveryOptions>();
        var bus = Substitute.For<IMessageBus>();
        bus.PublishAsync(Arg.Is<IIntegrationEvent>(e => ReferenceEquals(e, message)),
                Arg.Do<DeliveryOptions>(options.Add))
            .Returns(ValueTask.CompletedTask);
        IIntegrationEventPublisher publisher = new IntegrationEventPublisher(bus);

        await publisher.PublishAsync(message, delivery);
        await publisher.PublishAsync(message, delivery);

        Assert.Equal(2, options.Count);
        Assert.All(options, option =>
        {
            Assert.Equal(message.ReceiptId.ToString("N"), option.DeduplicationId);
            Assert.Equal(message.ReceiptId.ToString("D"), option.Headers["lab-message-id"]);
            Assert.Equal(message.ProductId.ToString("N"), option.PartitionKey);
        });
    }
}
