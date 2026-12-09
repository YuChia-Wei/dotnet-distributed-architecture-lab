using System;
using ArchPrecept.Contracts.Domain;

namespace InventoryControl.Domains.DomainEvents;

public class StockReturned : IDomainEvent
{
    public StockReturned(Guid inventoryItemId, Guid productId, int returnedQuantity, int currentStock, DateTime occurredOn)
    {
        this.InventoryItemId = inventoryItemId;
        this.ProductId = productId;
        this.ReturnedQuantity = returnedQuantity;
        this.CurrentStock = currentStock;
        this.OccurredOn = occurredOn;
    }

    public Guid EventId { get; init; } = Guid.NewGuid();

    public Guid InventoryItemId { get; }

    public Guid ProductId { get; }
    public int ReturnedQuantity { get; }
    public int CurrentStock { get; }

    /// <summary>
    /// 事件發生的時間
    /// </summary>
    public DateTime OccurredOn { get; init; }
}
