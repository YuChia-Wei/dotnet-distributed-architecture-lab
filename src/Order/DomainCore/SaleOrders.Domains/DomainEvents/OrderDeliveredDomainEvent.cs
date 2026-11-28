using Lab.BuildingBlocks.Domains;

namespace SaleOrders.Domains.DomainEvents;

/// <summary>
/// 訂單已完成交付之領域事件
/// </summary>
public sealed record OrderDeliveredDomainEvent(Guid OrderId, string Reason, DateTime OccurredOn) : IDomainEvent, ArchPrecept.Contracts.Domain.IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}
