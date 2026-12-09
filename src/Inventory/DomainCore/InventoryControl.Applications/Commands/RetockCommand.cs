using System;
using System.Threading.Tasks;
using InventoryControl.Applications.Repositories;
using InventoryControl.Applications.Queries;
using InventoryControl.Applications.Outbox;
using ArchPrecept.Contracts.Application;
using Lab.BoundedContextContracts.Inventory.IntegrationEvents;
using ArchPrecept.Contracts.Application.Messaging;

namespace InventoryControl.Applications.UseCases;

/// <summary>
/// 退貨回補 use case 的輸入資料。
/// </summary>
public sealed class RestockInput
{
    /// <summary>
    /// 初始化退貨回補 use case 的輸入資料。
    /// </summary>
    /// <param name="productId">商品識別碼。</param>
    /// <param name="quantity">回補數量。</param>
    public RestockInput(Guid productId, int quantity)
    {
        this.ProductId = productId;
        this.Quantity = quantity;
    }

    /// <summary>
    /// 商品識別碼。
    /// </summary>
    public Guid ProductId { get; }

    /// <summary>
    /// 回補數量。
    /// </summary>
    public int Quantity { get; }
}

/// <summary>
/// 定義退貨回補 use case 的入口。
/// </summary>
public interface IRestockUseCase
{
    /// <summary>
    /// 執行退貨回補流程。
    /// </summary>
    /// <param name="input">退貨回補所需的輸入資料。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    /// <returns>回補結果。</returns>
    Task<Result<RestockOutput>> ExecuteAsync(RestockInput input, CancellationToken cancellationToken);
}

/// <summary>
/// 退貨回補 use case 的預設實作。
/// </summary>
public class RestockUseCase(
    IInventoryItemDomainRepository repository,
    IInventoryItemQueryRepository queries,
    IInventoryStockOutbox outbox,
    TimeProvider clock) : IRestockUseCase
{
    /// <summary>
    /// 執行退貨回補 use case。
    /// </summary>
    /// <param name="input">退貨回補所需的輸入資料。</param>
    /// <param name="cancellationToken">取消權杖。</param>
    /// <returns>回補結果。</returns>
    public async Task<Result<RestockOutput>> ExecuteAsync(
        RestockInput input,
        CancellationToken cancellationToken)
    {
        var itemId = await queries.FindByProductIdAsync(input.ProductId, cancellationToken);
        var inventoryItem = itemId is null
            ? null
            : await repository.FindByIdAsync(itemId.Id, cancellationToken);
        if (inventoryItem is null)
        {
            return Result<RestockOutput>.Failure("InventoryItemNotFound");
        }

        var expectedStock = inventoryItem.Stock;
        var occurredOn = clock.GetUtcNow();
        var stockResult = inventoryItem.Restock(input.Quantity, occurredOn);

        if (!stockResult.IsSuccess)
        {
            return Result<RestockOutput>.Failure(stockResult.ErrorMessage!);
        }

        await outbox.SaveAndStageAsync(
            inventoryItem,
            expectedStock,
            new InventoryOutboxMessage(
                new ProductStockReturnedIntegrationEvent(
                    inventoryItem.Id,
                    input.ProductId,
                    input.Quantity,
                    inventoryItem.Stock,
                    occurredOn.UtcDateTime),
                new IntegrationMessageDelivery(Guid.CreateVersion7(), input.ProductId.ToString("N"))),
            cancellationToken);

        return Result<RestockOutput>.Success(new RestockOutput(inventoryItem.Stock));
    }
}

/// <summary>
/// 退貨回補 use case 的成功輸出資料。
/// </summary>
public sealed class RestockOutput
{
    /// <summary>
    /// 初始化退貨回補輸出資料。
    /// </summary>
    /// <param name="currentStock">目前庫存數量。</param>
    public RestockOutput(int currentStock)
    {
        this.CurrentStock = currentStock;
    }

    /// <summary>
    /// 目前庫存數量。
    /// </summary>
    public int CurrentStock { get; }
}
