using System.Threading.Tasks;
using ArchPrecept.Contracts.Application.Messaging;
using ArchPrecept.Contracts.Messaging;
using Microsoft.Extensions.Logging;
using Wolverine;

namespace InventoryControl.Infrastructure.BuildingBlocks;

/// <inheritdoc />
public sealed class IntegrationEventPublisher(IMessageBus messageBus, ILogger<IntegrationEventPublisher> logger) : IIntegrationEventPublisher
{
    /// <inheritdoc />
    public async Task PublishAsync(IIntegrationEvent integrationEvent)
    {
        logger.LogInformation("publish integration event: {IntegrationEvent}", integrationEvent);
        await messageBus.PublishAsync(integrationEvent);
    }

    /// <inheritdoc />
    public async Task PublishAsync(IIntegrationEvent integrationEvent, IntegrationMessageDelivery delivery)
    {
        logger.LogInformation(
            "Publish integration event {MessageId}: {IntegrationEvent}",
            delivery.MessageId,
            integrationEvent);

        var options = new DeliveryOptions
        {
            DeduplicationId = delivery.MessageId.ToString("N"),
            PartitionKey = delivery.PartitionKey
        };
        options.WithHeader("lab-message-id", delivery.MessageId.ToString("D"));
        await messageBus.PublishAsync(integrationEvent, options);
    }
}
