using System;
using ArchPrecept.Contracts.Domain;

namespace InventoryControl.Domains.DomainEvents;

public class StockDecreased : IDomainEvent
{
    public StockDecreased(Guid inventoryItemId, Guid productId, int decreasedQuantity, int currentStock, DateTime occurredOn)
    {
        this.InventoryItemId = inventoryItemId;
        this.ProductId = productId;
        this.DecreasedQuantity = decreasedQuantity;
        this.CurrentStock = currentStock;
        this.OccurredOn = occurredOn;
    }

    public Guid EventId { get; init; } = Guid.NewGuid();

    public Guid ProductId { get; }

    public Guid InventoryItemId { get; }
    public int DecreasedQuantity { get; }
    public int CurrentStock { get; }

    /// <summary>
    /// 事件發生的時間
    /// </summary>
    public DateTime OccurredOn { get; init; }
}