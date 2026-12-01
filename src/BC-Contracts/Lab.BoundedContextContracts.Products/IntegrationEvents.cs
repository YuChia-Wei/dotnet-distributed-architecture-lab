using System.Text.Json.Serialization;
using ArchPrecept.Contracts.Messaging;

namespace Lab.BoundedContextContracts.Products.IntegrationEvents;

public record ProductItem(Guid ProductId, int Quantity);

public record ProductStockDeducted : IIntegrationEvent
{
    public ProductStockDeducted(
        Guid OrderId,
        List<ProductItem> Products)
        : this(OrderId, Products, DateTime.UtcNow)
    {
    }

    [JsonConstructor]
    public ProductStockDeducted(
        Guid orderId,
        List<ProductItem> products,
        DateTime occurredOn)
    {
        OrderId = orderId;
        Products = products;
        OccurredOn = occurredOn;
    }

    public Guid OrderId { get; init; }
    public List<ProductItem> Products { get; init; }

    /// <summary>
    /// 發生時間
    /// </summary>
    public DateTime OccurredOn { get; }

    public void Deconstruct(
        out Guid OrderId,
        out List<ProductItem> Products)
    {
        OrderId = this.OrderId;
        Products = this.Products;
    }
}

public record ProductStockDeductionFailed : IIntegrationEvent
{
    public ProductStockDeductionFailed(
        Guid OrderId,
        string Reason,
        List<ProductItem> Products)
        : this(OrderId, Reason, Products, DateTime.UtcNow)
    {
    }

    [JsonConstructor]
    public ProductStockDeductionFailed(
        Guid orderId,
        string reason,
        List<ProductItem> products,
        DateTime occurredOn)
    {
        OrderId = orderId;
        Reason = reason;
        Products = products;
        OccurredOn = occurredOn;
    }

    public Guid OrderId { get; init; }
    public string Reason { get; init; }
    public List<ProductItem> Products { get; init; }

    /// <summary>
    /// 發生時間
    /// </summary>
    public DateTime OccurredOn { get; }

    public void Deconstruct(
        out Guid OrderId,
        out string Reason,
        out List<ProductItem> Products)
    {
        OrderId = this.OrderId;
        Reason = this.Reason;
        Products = this.Products;
    }
}