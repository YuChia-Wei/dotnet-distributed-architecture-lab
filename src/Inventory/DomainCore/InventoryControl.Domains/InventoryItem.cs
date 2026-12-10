using System;
using InventoryControl.Domains.DomainEvents;
using InventoryControl.Domains.DomainResults;
using ArchPrecept.Contracts.Domain;

namespace InventoryControl.Domains;

/// <summary>
/// 貨品庫存 Aggregate Root
/// </summary>
public class InventoryItem : AggregateRoot<Guid>
{
    /// <summary>
    /// ctor (for ORM)
    /// </summary>
    private InventoryItem() { }

    public InventoryItem(Guid productId, int stock, DateTimeOffset occurredOn)
    {
        this.Id = Guid.CreateVersion7(occurredOn);
        this.ProductId = productId;
        this.Stock = stock;
    }

    public Guid ProductId { get; private set; }

    public int Stock { get; private set; }

    /// <summary>
    /// Reduces the product's stock by the specified quantity.
    /// </summary>
    /// <param name="quantity">The amount by which to decrease the stock.</param>
    /// <param name="occurredOn">The instant supplied for this stock operation.</param>
    /// <exception cref="InvalidOperationException">Thrown when the specified quantity is greater than the current stock.</exception>
    public StockDecreaseResult DecreaseStock(int quantity, DateTimeOffset occurredOn)
    {
        if (quantity < 0)
        {
            throw new InvalidOperationException("Invalid quantity.");
        }

        if (this.Stock < quantity)
        {
            // 預期中的業務結果：庫存不足，不建議用 Exception
            return StockDecreaseResult.Fail(
                "InsufficientStock",
                "Available stock is not enough.");
        }

        this.Stock -= quantity;

        this.AddDomainEvent(new StockDecreased(this.Id, this.ProductId, quantity, this.Stock, occurredOn.UtcDateTime));

        return StockDecreaseResult.Success();
    }

    /// <summary>
    /// Increases the product's stock by the specified quantity.
    /// </summary>
    /// <param name="quantity">The amount by which to increase the stock.</param>
    /// <param name="occurredOn">The instant supplied for this stock operation.</param>
    public StockIncreaseResult IncreaseStock(int quantity, DateTimeOffset occurredOn)
    {
        this.Stock += quantity;

        this.AddDomainEvent(new StockIncreased(this.Id, this.ProductId, quantity, this.Stock, occurredOn.UtcDateTime));

        return StockIncreaseResult.Success();
    }

    /// <summary>
    /// 將商品庫存補回指定數量。
    /// </summary>
    /// <param name="quantity">補回的庫存數量。</param>
    /// <param name="occurredOn">The instant supplied for this stock operation.</param>
    public StockReturnResult Restock(int quantity, DateTimeOffset occurredOn)
    {
        this.Stock += quantity;

        this.AddDomainEvent(new StockReturned(this.Id, this.ProductId, quantity, this.Stock, occurredOn.UtcDateTime));

        return StockReturnResult.Success();
    }
}