using System.Text.Json;
using Commerce.Testing;
using Dapper;
using InventoryControl.Applications.Receipts;
using InventoryControl.Infrastructure.Persistence;
using Lab.BoundedContextContracts.Inventory.IntegrationEvents;
using Microsoft.EntityFrameworkCore;
using Procurement.Domains;

namespace CommerceFlow.Tests;

public sealed class ProcurementReceiptFlowTests
{
    [Fact]
    public async Task Given_a_lost_supplier_response_when_reconciled_then_only_a_delivered_receipt_can_increase_stock()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var lab = new CommerceFlowFixture();
        await lab.StartAsync(ct);
        var productId = Guid.NewGuid();
        await using var inventory = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(lab.InventoryDatabase).Options);
        using var flow = new ProcurementFlow(productId, inventory, loseSubmissionResponse: true);

        // Given a purchase committed locally whose original POST lost its response (P04).
        var quote = await flow.QuoteAsync(ct);
        var purchase = await flow.CreateAsync(quote, 2, ct);
        var id = purchase.Order.Id;
        var receiptId = Guid.NewGuid();
        Assert.Equal(PurchaseOrderState.SubmissionUnknown, purchase.Order.State);
        var premature = await Assert.ThrowsAsync<ProcurementRuleException>(() => flow.ReceiveAsync(id, receiptId, 2, ct));
        Assert.Equal("receipt_state_conflict", premature.Code);
        Assert.Equal(0, flow.EnqueueCommittedReceipts());

        // When lookup confirms the supplier's existing order, no second POST or stock write is needed.
        var confirmed = await flow.ReconcileAsync(id, ct);
        Assert.Equal(PurchaseOrderState.Accepted, confirmed.State);
        Assert.Equal("vendor-42", confirmed.SupplierOrderId);
        Assert.Equal([
            (HttpMethod.Get, "/supplier/catalog/REAL-001"),
            (HttpMethod.Post, "/supplier/orders"),
            (HttpMethod.Get, $"/supplier/orders/by-client-request/{flow.ClientRequestId:D}")
        ], flow.SupplierRequests);
        Assert.Equal(0, confirmed.ReceivedQuantity);
        Assert.Equal(0, flow.EnqueueCommittedReceipts());

        // Then a committed receipt survives an Inventory failure; initialization enables a retry (R07).
        var received = await flow.ReceiveAsync(id, receiptId, 2, ct);
        Assert.Equal(PurchaseOrderState.Received, received.Order.State);
        Assert.Equal(1, flow.EnqueueCommittedReceipts());
        var missing = await Assert.ThrowsAsync<InventoryGoodsReceiptException>(() => flow.DeliverNextAsync(ct));
        Assert.Equal("InventoryItemNotFound", missing.Code);
        Assert.Null(await lab.ReadStockAsync(productId, ct));
        Assert.Equal(0, await lab.InventoryDatabase.ExecuteScalarAsync<int>("SELECT count(*) FROM inventorygoodsreceipts"));
        Assert.Equal(0, await lab.InventoryDatabase.ExecuteScalarAsync<int>("SELECT count(*) FROM inventoryintegrationoutbox"));

        await lab.InitializeStockAsync(productId, 0, ct);
        var delivered = await flow.DeliverNextAsync(ct);
        Assert.Equal(receiptId, delivered.ReceiptId);
        Assert.Equal(2, await lab.ReadStockAsync(productId, ct));
        await AssertReceiptInInventory(lab, receiptId, id, productId, 2, 2);
    }

    [Fact]
    public async Task Given_ten_ordered_when_six_then_four_arrive_then_replays_and_over_receipt_preserve_both_ledgers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var lab = new CommerceFlowFixture();
        await lab.StartAsync(ct);
        var productId = Guid.NewGuid();
        await lab.InitializeStockAsync(productId, 20, ct);
        await using var inventory = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(lab.InventoryDatabase).Options);
        using var flow = new ProcurementFlow(productId, inventory);

        // Given stock 20 and an accepted purchase for 10; acceptance has no receipt effect (R01).
        var quote = await flow.QuoteAsync(ct);
        var purchase = await flow.CreateAsync(quote, 10, ct);
        var id = purchase.Order.Id;
        var firstId = Guid.NewGuid();
        var lastId = Guid.NewGuid();
        Assert.Equal(PurchaseOrderState.Accepted, purchase.Order.State);
        Assert.Equal(0, flow.EnqueueCommittedReceipts());
        Assert.Equal(20, await lab.ReadStockAsync(productId, ct));

        // When six are physically received, the local commit precedes Inventory observation.
        var partial = await flow.ReceiveAsync(id, firstId, 6, ct);
        Assert.True(partial.Created);
        Assert.Equal(PurchaseOrderState.PartiallyReceived, partial.Order.State);
        Assert.Equal(6, partial.Order.ReceivedQuantity);
        Assert.Equal(1, flow.EnqueueCommittedReceipts());
        Assert.Equal(20, await lab.ReadStockAsync(productId, ct));
        var firstDelivery = await flow.DeliverNextAsync(ct);
        Assert.Equal(26, await lab.ReadStockAsync(productId, ct));
        await AssertReceiptInInventory(lab, firstId, id, productId, 6, 26);

        // Then five exceeds the remaining four (R06); both producer and consumer replays are inert (R03).
        var excess = await Assert.ThrowsAsync<ProcurementRuleException>(() => flow.ReceiveAsync(id, lastId, 5, ct));
        Assert.Equal("over_receipt", excess.Code);
        var replay = await flow.ReceiveAsync(id, firstId, 6, ct);
        Assert.False(replay.Created);
        Assert.Equal(partial.Receipt, replay.Receipt);
        Assert.Equal(partial.Order.Version, replay.Order.Version);
        Assert.Equal(0, flow.EnqueueCommittedReceipts());
        flow.Redeliver(firstDelivery);
        await flow.DeliverNextAsync(ct);
        Assert.Equal(26, await lab.ReadStockAsync(productId, ct));
        Assert.Equal(1, await lab.InventoryDatabase.ExecuteScalarAsync<int>("SELECT count(*) FROM inventorygoodsreceipts"));
        Assert.Equal(1, await lab.InventoryDatabase.ExecuteScalarAsync<int>("SELECT count(*) FROM inventoryintegrationoutbox"));

        var final = await flow.ReceiveAsync(id, lastId, 4, ct);
        Assert.True(final.Created);
        var reloaded = Assert.IsType<PurchaseOrder>(await flow.ReloadAsync(id, ct));
        Assert.Equal(PurchaseOrderState.Received, reloaded.State);
        Assert.Equal(10, reloaded.ReceivedQuantity);
        Assert.Equal([firstId, lastId], reloaded.Receipts.Select(r => r.ReceiptId));
        Assert.Equal(1, flow.EnqueueCommittedReceipts());
        await flow.DeliverNextAsync(ct);
        Assert.Equal(30, await lab.ReadStockAsync(productId, ct));
        await AssertReceiptInInventory(lab, lastId, id, productId, 4, 30);
    }

    private static async Task AssertReceiptInInventory(CommerceFlowFixture lab, Guid receiptId, Guid purchaseOrderId,
        Guid productId, int received, int resultingStock)
    {
        var row = await lab.InventoryDatabase.QuerySingleAsync<(string OrderId, string Product, int Quantity, int Stock)>(
            "SELECT purchaseorderid, productid, quantity, resultingstock FROM inventorygoodsreceipts WHERE lower(receiptid) = @Id",
            new { Id = receiptId.ToString("D") });
        Assert.Equal((purchaseOrderId, productId, received, resultingStock), (Guid.Parse(row.OrderId), Guid.Parse(row.Product), row.Quantity, row.Stock));

        var payload = await lab.InventoryDatabase.QuerySingleAsync<string>(
            "SELECT data FROM inventoryintegrationoutbox WHERE lower(id) = @Id AND partitionkey = @Product AND messagetype = @Type",
            new { Id = receiptId.ToString("D"), Product = productId.ToString("N"), Type = nameof(ProductStockIncreasedIntegrationEvent) });
        var increased = JsonSerializer.Deserialize<ProductStockIncreasedIntegrationEvent>(payload)!;
        Assert.Equal((productId, received, resultingStock), (increased.ProductId, increased.IncreasedQuantity, increased.CurrentStock));
    }
}
