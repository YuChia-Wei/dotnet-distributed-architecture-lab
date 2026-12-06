using System.Text.Json;
using Dapper;
using Lab.BoundedContextContracts.Inventory.IntegrationEvents;
using Lab.BoundedContextContracts.Inventory.Interactions;
using Microsoft.Extensions.DependencyInjection;
using SaleOrders.Applications.Gateways;
using SaleOrders.Applications.Repositories;
using SaleOrders.Applications.UseCases;
using SaleOrders.Domains;

namespace CommerceFlow.Tests;

public sealed class OrderFulfillmentTests
{
    [Fact]
    public async Task Reserved_order_replays_its_history_through_shipping_and_delivery()
    {
        // Given a catalog product and an explicitly initialized stock of five.
        var ct = TestContext.Current.CancellationToken;
        await using var lab = new CommerceFlowFixture();
        await lab.StartAsync(ct);
        var product = await lab.CreateProductAsync("Desk lamp", 15m, ct);
        var catalogItem = await lab.ReadProductAsync(product.Id, ct);
        Assert.Equal((product.Id, "Desk lamp", 15m), (catalogItem.Id, catalogItem.Name, catalogItem.Price));
        await lab.InitializeStockAsync(catalogItem.Id, 5, ct);
        var orderDate = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var input = new PlaceOrderInput(Guid.NewGuid(), orderDate, 30m, product.Id, product.Name, 2);

        // When the buyer orders two, Inventory receives a duplicate of that reservation,
        // and fulfillment repeats a shipping command before delivering.
        var placed = await lab.PlaceAsync(input, ct);
        Assert.True(placed.IsSuccess, placed.ErrorMessage);
        var orderId = placed.Value!.OrderId;
        using var scope = lab.CreateScope();
        var services = scope.ServiceProvider;
        var replay = await services.GetRequiredService<IInventoryGateway>().ReserveAsync(
            new ReserveInventoryRequestContract { OperationId = input.OperationId, ProductId = product.Id, Quantity = 2 }, ct);
        var ship = services.GetRequiredService<IShipOrderUseCase>();
        await ship.ExecuteAsync(new ShipOrderInput(orderId, "Picked up"), ct);
        await ship.ExecuteAsync(new ShipOrderInput(orderId, "Duplicate notification"), ct);
        await services.GetRequiredService<IDeliverOrderUseCase>().ExecuteAsync(new DeliverOrderInput(orderId, "Signed"), ct);

        // Then one stock decrement survives both requests. Three committed domain events
        // reconstruct the original order and its final state without new pending changes.
        Assert.True(replay.Result);
        Assert.Equal(input.OperationId, replay.OperationId);
        Assert.Equal(3, await lab.ReadStockAsync(product.Id, ct));
        var staged = await lab.InventoryDatabase.QuerySingleAsync<(string Id, string PartitionKey, string MessageType, string Data)>(
            "SELECT id, partitionkey, messagetype, data FROM inventoryintegrationoutbox");
        Assert.Equal(input.OperationId, Guid.Parse(staged.Id));
        Assert.Equal(product.Id.ToString("N"), staged.PartitionKey);
        Assert.Equal(nameof(ProductStockDecreasedIntegrationEvent), staged.MessageType);
        var decrement = JsonSerializer.Deserialize<ProductStockDecreasedIntegrationEvent>(staged.Data);
        Assert.NotNull(decrement);
        Assert.Equal(product.Id, decrement.ProductId);
        Assert.Equal(2, decrement.DecreasedQuantity);
        Assert.Equal(3, decrement.CurrentStock);
        var order = await services.GetRequiredService<IOrderDomainRepository>().FindByIdAsync(orderId, ct);
        Assert.NotNull(order);
        Assert.Equal(orderId, order.Id);
        Assert.Equal(product.Id, order.ProductId);
        Assert.Equal("Desk lamp", order.ProductName);
        Assert.Equal(orderDate, order.OrderDate);
        Assert.Equal(30m, order.TotalAmount);
        Assert.Equal(2, order.Quantity);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(3, order.Version);
        Assert.Empty(order.DomainEvents);
        var messages = await lab.OrdersDatabase.QueryAsync<string>(
            "SELECT MessageType FROM OrderIntegrationOutbox WHERE AggregateId = @orderId ORDER BY rowid", new { orderId });
        Assert.Equal(["OrderPlaced", "OrderShipped", "OrderDelivered"], messages);
    }

    [Theory]
    [InlineData(null, "InventoryItemNotFound")]
    [InlineData(1, "InventoryIsNotEnough")]
    public async Task Rejected_reservation_preserves_stock_and_creates_no_order(int? available, string failure)
    {
        // Given a catalog product with missing or insufficient stock.
        var ct = TestContext.Current.CancellationToken;
        await using var lab = new CommerceFlowFixture();
        await lab.StartAsync(ct);
        var product = await lab.CreateProductAsync("Desk lamp", 15m, ct);
        if (available.HasValue)
        {
            await lab.InitializeStockAsync(product.Id, available.Value, ct);
        }
        var operationId = Guid.NewGuid();

        // When the buyer tries to order two units.
        var result = await lab.PlaceAsync(new PlaceOrderInput(operationId, DateTime.UtcNow, 30m, product.Id, product.Name, 2), ct);

        // Then Inventory records the distinct failure for this operation. Orders writes nothing.
        Assert.False(result.IsSuccess);
        Assert.Equal("Inventory is not enough.", result.ErrorMessage);
        Assert.Equal(available, await lab.ReadStockAsync(product.Id, ct));
        Assert.Equal(failure, await lab.InventoryDatabase.QuerySingleAsync<string>(
            "SELECT failurereason FROM inventoryreservationoperations WHERE operationid = @operationId", new { operationId }));
        Assert.Equal(0L, await lab.InventoryDatabase.ExecuteScalarAsync<long>("SELECT count(*) FROM inventoryintegrationoutbox"));
        Assert.Equal(0L, await lab.OrdersDatabase.ExecuteScalarAsync<long>("SELECT count(*) FROM OrderEvents"));
        Assert.Equal(0L, await lab.OrdersDatabase.ExecuteScalarAsync<long>("SELECT count(*) FROM Orders"));
        Assert.Equal(0L, await lab.OrdersDatabase.ExecuteScalarAsync<long>("SELECT count(*) FROM OrderIntegrationOutbox"));
    }
}
