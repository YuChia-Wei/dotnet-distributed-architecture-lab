using Lab.BoundedContextContracts.Orders.IntegrationEvents;
using SaleOrders.Applications.Repositories;

namespace SaleOrders.Applications.UseCases;

/// <summary>
/// 發貨訂單 use case 的輸入資料。
/// </summary>
public sealed class ShipOrderInput
{
    /// <summary>
    /// 初始化發貨訂單 use case 的輸入資料。
    /// </summary>
    /// <param name="orderId">訂單識別碼。</param>
    /// <param name="reason">狀態變更原因。</param>
    public ShipOrderInput(Guid orderId, string reason)
    {
        this.OrderId = orderId;
        this.Reason = reason;
    }

    /// <summary>
    /// 訂單識別碼。
    /// </summary>
    public Guid OrderId { get; }

    /// <summary>狀態變更原因。</summary>
    public string Reason { get; }
}

/// <summary>
/// 定義發貨訂單 use case 的入口。
/// </summary>
public interface IShipOrderUseCase
{
    /// <summary>
    /// 將指定訂單標記為已發貨。
    /// </summary>
    /// <param name="input">發貨訂單所需的輸入資料。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    Task ExecuteAsync(ShipOrderInput input, CancellationToken cancellationToken);
}

/// <summary>
/// 發貨訂單 use case 的預設實作。
/// </summary>
public class ShipOrderUseCase(
    IOrderDomainRepository repository,
    IOrderEventCommitter committer,
    TimeProvider clock) : IShipOrderUseCase
{
    /// <summary>
    /// 執行發貨訂單流程。
    /// </summary>
    /// <param name="input">發貨訂單所需的輸入資料。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    public async Task ExecuteAsync(ShipOrderInput input, CancellationToken cancellationToken)
    {
        var order = await repository.FindByIdAsync(input.OrderId, cancellationToken) ?? throw new KeyNotFoundException($"Order {input.OrderId} not found");

        var occurredOn = clock.GetUtcNow();
        if (!order.Ship(input.Reason, occurredOn))
        {
            return;
        }

        await committer.CommitAsync(
            order,
            [new OrderShipped(order.Id, input.Reason, occurredOn.UtcDateTime)],
            cancellationToken);
    }
}
