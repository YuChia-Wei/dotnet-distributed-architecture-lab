using Commerce.Testing;
using InventoryControl.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Procurement.Domains;
using SaleOrders.Applications.Repositories;
using SaleOrders.Applications.UseCases;
using SaleOrders.Domains;

namespace CommerceFlow.Tests;

public sealed class ReplenishmentToSaleTests
{
    [Fact]
    public async Task Received_stock_fulfils_a_new_order_but_does_not_revive_a_rejected_reservation()
    {
        // Given two units on hand, a buyer wants five. The supplier accepts a purchase for five.
        var ct = TestContext.Current.CancellationToken;
        await using var lab = new CommerceFlowFixture();
        await lab.StartAsync(ct);
        var created = await lab.CreateProductAsync("Desk fan", 20m, ct);
        var product = await lab.ReadProductAsync(created.Id, ct);
        Assert.Equal((created.Id, "Desk fan", 20m), (product.Id, product.Name, product.Price));
        await lab.InitializeStockAsync(product.Id, 2, ct);
        using var receiptScope = lab.CreateScope();
        using var procurement = new ProcurementFlow(product.Id,
            receiptScope.ServiceProvider.GetRequiredService<InventoryDbContext>());
        var purchase = await procurement.CreateAsync(await procurement.QuoteAsync(ct), 5, ct);
        Assert.Equal(PurchaseOrderState.Accepted, purchase.Order.State);

        var orderDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        PlaceOrderInput Request(Guid id) => new(id, orderDate, 100m, product.Id, product.Name, 5);

        // When three units arrive, Procurement records a partial receipt before Inventory consumes it.
        var firstReceipt = await procurement.ReceiveAsync(purchase.Order.Id, Guid.NewGuid(), 3, ct);
        Assert.Equal(PurchaseOrderState.PartiallyReceived, firstReceipt.Order.State);
        Assert.Equal(1, procurement.EnqueueCommittedReceipts());
        Assert.Equal(2, await lab.ReadStockAsync(product.Id, ct));
        var firstAttempt = Request(Guid.NewGuid());
        Assert.False((await lab.PlaceAsync(firstAttempt, ct)).IsSuccess);

        // Then the consumer makes exactly five available. The original rejection is terminal.
        var delivered = await procurement.DeliverNextAsync(ct);
        Assert.Equal(firstReceipt.Receipt.ReceiptId, delivered.ReceiptId);
        Assert.Equal(5, await lab.ReadStockAsync(product.Id, ct));
        Assert.False((await lab.PlaceAsync(firstAttempt, ct)).IsSuccess);
        Assert.Equal(5, await lab.ReadStockAsync(product.Id, ct));

        // A fresh operation reserves all five; its committed history identifies the same catalog item.
        var sale = await lab.PlaceAsync(Request(Guid.NewGuid()), ct);
        Assert.True(sale.IsSuccess, sale.ErrorMessage);
        Assert.Equal(0, await lab.ReadStockAsync(product.Id, ct));
        using var orderScope = lab.CreateScope();
        var orders = orderScope.ServiceProvider.GetRequiredService<IOrderDomainRepository>();
        var saved = await orders.FindByIdAsync(sale.Value!.OrderId, ct);
        Assert.NotNull(saved);
        Assert.Equal((product.Id, 5, 100m, OrderStatus.Placed), (saved.ProductId, saved.Quantity, saved.TotalAmount, saved.Status));

        // Completing the purchase restores only the two outstanding units.
        var lastReceipt = await procurement.ReceiveAsync(purchase.Order.Id, Guid.NewGuid(), 2, ct);
        Assert.Equal(PurchaseOrderState.Received, lastReceipt.Order.State);
        Assert.Equal(5, lastReceipt.Order.ReceivedQuantity);
        Assert.Equal(1, procurement.EnqueueCommittedReceipts());
        await procurement.DeliverNextAsync(ct);
        Assert.Equal(2, await lab.ReadStockAsync(product.Id, ct));
    }
}
