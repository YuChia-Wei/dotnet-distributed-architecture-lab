using Lab.BuildingBlocks.Domains;

namespace SaleOrders.Domains.DomainEvents;

public sealed record OrderPlacedDomainEvent(
    Guid OrderId,
    DateTime OrderDate,
    decimal TotalAmount,
    Guid ProductId,
    string ProductName,
    int Quantity,
    DateTime OccurredOn)
    : IDomainEvent, ArchPrecept.Contracts.Domain.IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
}
