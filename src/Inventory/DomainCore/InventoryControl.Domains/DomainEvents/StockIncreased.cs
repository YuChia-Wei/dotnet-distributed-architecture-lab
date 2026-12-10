using System;
using ArchPrecept.Contracts.Domain;

namespace InventoryControl.Domains.DomainEvents;

public class StockIncreased : IDomainEvent
{
    public StockIncreased(Guid inventoryItemId, Guid productId, int increasedQuantity, int currentStock, DateTime occurredOn)
    {
        this.InventoryItemId = inventoryItemId;
        this.ProductId = productId;
        this.IncreasedQuantity = increasedQuantity;
        this.CurrentStock = currentStock;
        this.OccurredOn = occurredOn;
    }

    public Guid EventId { get; init; } = Guid.NewGuid();

    public Guid InventoryItemId { get; }

    public Guid ProductId { get; }
    public int IncreasedQuantity { get; }
    public int CurrentStock { get; }

    /// <summary>
    /// 事件發生的時間
    /// </summary>
    public DateTime OccurredOn { get; init; }
}