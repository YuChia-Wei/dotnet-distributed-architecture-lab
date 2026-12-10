using Lab.BoundedContextContracts.Orders.IntegrationEvents;
using SaleOrders.Applications.Repositories;

namespace SaleOrders.Applications.UseCases;

/// <summary>
/// 取消訂單 use case 的輸入資料。
/// </summary>
public sealed class CancelOrderInput
{
    /// <summary>
    /// 初始化取消訂單 use case 的輸入資料。
    /// </summary>
    /// <param name="orderId">訂單識別碼。</param>
    /// <param name="reason">狀態變更原因。</param>
    public CancelOrderInput(Guid orderId, string reason)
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
/// 定義取消訂單 use case 的入口。
/// </summary>
public interface ICancelOrderUseCase
{
    /// <summary>
    /// 取消指定訂單。
    /// </summary>
    /// <param name="input">取消訂單所需的輸入資料。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    Task ExecuteAsync(CancelOrderInput input, CancellationToken cancellationToken);
}

/// <summary>
/// 取消訂單 use case 的預設實作。
/// </summary>
public class CancelOrderUseCase(
    IOrderDomainRepository repository,
    IOrderEventCommitter committer,
    TimeProvider clock) : ICancelOrderUseCase
{
    /// <summary>
    /// 執行取消訂單流程。
    /// </summary>
    /// <param name="input">取消訂單所需的輸入資料。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    public async Task ExecuteAsync(CancelOrderInput input, CancellationToken cancellationToken)
    {
        var order = await repository.FindByIdAsync(input.OrderId, cancellationToken) ?? throw new KeyNotFoundException($"Order {input.OrderId} not found");

        var occurredOn = clock.GetUtcNow();
        if (!order.Cancel(input.Reason, occurredOn))
        {
            return;
        }

        await committer.CommitAsync(
            order,
            [new OrderCancelled(order.Id, input.Reason, occurredOn.UtcDateTime)],
            cancellationToken);
    }
}
