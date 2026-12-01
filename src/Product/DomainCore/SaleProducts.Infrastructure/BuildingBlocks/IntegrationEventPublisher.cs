using ArchPrecept.Contracts.Application.Messaging;
using ArchPrecept.Contracts.Messaging;
using Wolverine;

namespace SaleProducts.Infrastructure.BuildingBlocks;

/// <inheritdoc />
public sealed class IntegrationEventPublisher(IMessageBus messageBus) : IIntegrationEventPublisher
{
    /// <inheritdoc />
    public async Task PublishAsync(IIntegrationEvent integrationEvent)
    {
        await messageBus.PublishAsync(integrationEvent);
    }

    /// <inheritdoc />
    public async Task PublishAsync(IIntegrationEvent integrationEvent, IntegrationMessageDelivery delivery)
    {
        var options = new DeliveryOptions
        {
            DeduplicationId = delivery.MessageId.ToString("N"),
            PartitionKey = delivery.PartitionKey
        };
        options.WithHeader("lab-message-id", delivery.MessageId.ToString("D"));
        await messageBus.PublishAsync(integrationEvent, options);
    }
}
