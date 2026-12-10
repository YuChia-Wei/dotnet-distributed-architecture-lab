using ArchPrecept.Contracts.Domain;
using ArchPrecept.Contracts.Domain.EventSourcing;
using SaleOrders.Domains.DomainEvents;

namespace SaleOrders.Domains;

public class Order : EsAggregateRoot<Guid>
{
    /// <summary>
    /// 事件重播用建構子
    /// </summary>
    public Order(IEnumerable<IDomainEvent> events) : this()
    {
        LoadFromHistory(events);
    }

    /// <summary>
    /// ORM / 框架用無參數建構子
    /// </summary>
    public Order() : base(Guid.Empty)
    {
    }

    /// <summary>
    /// 建立訂單的建構式
    /// </summary>
    /// <param name="orderDate">訂單日期</param>
    /// <param name="totalAmount">訂單總金額</param>
    /// <param name="productId">產品識別碼</param>
    /// <param name="productName">產品名稱</param>
    /// <param name="quantity">數量</param>
    /// <param name="occurredOn">這次下單操作的發生時間</param>
    public Order(DateTime orderDate, decimal totalAmount, Guid productId, string productName, int quantity, DateTimeOffset occurredOn)
    {
        Apply(new OrderPlacedDomainEvent(Guid.CreateVersion7(occurredOn), orderDate, totalAmount, productId, productName, quantity, occurredOn.UtcDateTime));
    }

    /// <summary>
    /// 產品識別碼
    /// </summary>
    public Guid ProductId { get; private set; }

    /// <summary>
    /// 產品名稱
    /// </summary>
    public string ProductName { get; private set; }

    /// <summary>
    /// 訂購數量
    /// </summary>
    public int Quantity { get; private set; }

    /// <summary>
    /// 訂單日期
    /// </summary>
    public DateTime OrderDate { get; private set; }

    /// <summary>
    /// 訂單總金額
    /// </summary>
    public decimal TotalAmount { get; private set; }

    /// <summary>
    /// 訂單狀態
    /// </summary>
    public OrderStatus Status { get; private set; }

    /// <summary>
    /// 取消訂單
    /// </summary>
    public bool Cancel(string reason, DateTimeOffset occurredOn)
    {
        EnsureReasonProvided(reason);

        if (this.Status == OrderStatus.Cancelled)
        {
            return false;
        }

        Apply(new OrderCancelledDomainEvent(this.Id, reason, occurredOn.UtcDateTime));
        return true;
    }

    /// <summary>
    /// 設定訂單為已完成交付
    /// </summary>
    public bool Deliver(string reason, DateTimeOffset occurredOn)
    {
        EnsureReasonProvided(reason);

        if (this.Status == OrderStatus.Delivered)
        {
            return false;
        }

        Apply(new OrderDeliveredDomainEvent(this.Id, reason, occurredOn.UtcDateTime));
        return true;
    }

    /// <summary>
    /// 設定訂單為已出貨
    /// </summary>
    public bool Ship(string reason, DateTimeOffset occurredOn)
    {
        EnsureReasonProvided(reason);

        if (this.Status == OrderStatus.Shipped)
        {
            return false;
        }

        Apply(new OrderShippedDomainEvent(this.Id, reason, occurredOn.UtcDateTime));
        return true;
    }

    private static void EnsureReasonProvided(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A reason is required for an order state transition.", nameof(reason));
        }
    }

    /// <summary>
    /// 根據領域事件變更聚合根內部狀態
    /// </summary>
    protected override void When(IDomainEvent @event)
    {
        switch (@event)
        {
            case OrderPlacedDomainEvent e:
                this.Id = e.OrderId;
                this.OrderDate = e.OrderDate;
                this.TotalAmount = e.TotalAmount;
                this.ProductId = e.ProductId;
                this.ProductName = e.ProductName;
                this.Quantity = e.Quantity;
                this.Status = OrderStatus.Placed;
                break;

            case OrderCancelledDomainEvent:
                this.Status = OrderStatus.Cancelled;
                break;

            case OrderShippedDomainEvent:
                this.Status = OrderStatus.Shipped;
                break;

            case OrderDeliveredDomainEvent:
                this.Status = OrderStatus.Delivered;
                break;

            default:
                throw new InvalidOperationException($"Unsupported Order event: {@event.GetType().FullName}.");
        }
    }
}
