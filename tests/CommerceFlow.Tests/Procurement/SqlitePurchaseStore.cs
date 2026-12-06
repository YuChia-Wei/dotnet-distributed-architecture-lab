using System.Text.Json;
using Dapper;
using Lab.BoundedContextContracts.Procurement.IntegrationEvents;
using Microsoft.Data.Sqlite;
using Procurement.Applications;
using Procurement.Domains;

namespace Commerce.Testing;

// The production ports own a local transaction. This single-writer test adapter stores a snapshot
// and the emitted receipt together; every later operation rehydrates a fresh aggregate.
internal sealed class SqlitePurchaseStore : IDisposable, IPurchaseCreationCommitter,
    IPurchaseOrderRepository, IPurchaseSubmissionCommitter, IGoodsReceiptCommitter
{
    private readonly SqliteConnection db = new("Data Source=:memory:");

    public SqlitePurchaseStore()
    {
        db.Open();
        db.Execute("""
            CREATE TABLE purchases(id TEXT PRIMARY KEY, clientKey TEXT NOT NULL UNIQUE, snapshot TEXT NOT NULL);
            CREATE TABLE receipts(id TEXT PRIMARY KEY, purchaseId TEXT NOT NULL REFERENCES purchases(id), payload TEXT NOT NULL);
            """);
    }

    public void Dispose() => db.Dispose();

    public Task<CreateCommittedPurchase> CreateOrGetAsync(PurchaseOrder candidate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = candidate.Identity.ClientRequestId.ToString("D");
        var inserted = db.Execute("""
            INSERT INTO purchases VALUES (@Id, @Key, @Snapshot) ON CONFLICT(clientKey) DO NOTHING
            """, new { Id = candidate.Id.ToString("D"), Key = key, Snapshot = Snapshot(candidate) });
        var persisted = db.QuerySingle<string>("SELECT snapshot FROM purchases WHERE clientKey = @Key", new { Key = key });
        return Task.FromResult(new CreateCommittedPurchase(Restore(persisted), inserted == 1));
    }

    public Task<PurchaseOrder?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Read(id));
    }

    public Task<PurchaseOrder> ApplyOutcomeAsync(Guid id, SupplierOrderOutcome outcome, CancellationToken cancellationToken) =>
        Change(id, order => order.ApplySupplierOutcome(outcome.Accepted, outcome.SupplierOrderId, DateTimeOffset.UtcNow), cancellationToken);

    public Task<PurchaseOrder> MarkUnknownAsync(Guid id, CancellationToken cancellationToken) =>
        Change(id, order => order.MarkUnknown(DateTimeOffset.UtcNow), cancellationToken);

    public Task<ReceiptCommitResult> CommitAsync(Guid purchaseOrderId, Guid receiptId,
        Func<PurchaseOrder, ReceiptCommitResult> decide, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var transaction = db.BeginTransaction();
        var id = receiptId.ToString("D");
        var owner = db.QuerySingleOrDefault<string>("SELECT purchaseId FROM receipts WHERE id = @Id", new { Id = id }, transaction);
        if (owner is not null && owner != purchaseOrderId.ToString("D"))
            throw new ProcurementRuleException("receipt_identity_conflict", "Receipt belongs to a different purchase.");

        var order = Read(purchaseOrderId, transaction) ?? throw Missing();
        var committed = decide(order);
        if (committed.Created)
        {
            var receipt = committed.Receipt;
            var message = new GoodsReceived(receipt.ReceiptId, receipt.PurchaseOrderId, receipt.ProductId, receipt.Quantity, receipt.ReceivedAt);
            Save(order, transaction);
            db.Execute("INSERT INTO receipts VALUES (@Id, @PurchaseId, @Payload)",
                new { Id = id, PurchaseId = purchaseOrderId.ToString("D"), Payload = JsonSerializer.Serialize(message) }, transaction);
        }
        transaction.Commit();
        return Task.FromResult(committed);
    }

    public string[] ReadReceiptMessages() =>
        db.Query<string>("SELECT payload FROM receipts ORDER BY rowid").ToArray();

    private Task<PurchaseOrder> Change(Guid id, Action<PurchaseOrder> change, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var transaction = db.BeginTransaction();
        var order = Read(id, transaction) ?? throw Missing();
        change(order);
        Save(order, transaction);
        transaction.Commit();
        return Task.FromResult(order);
    }

    private PurchaseOrder? Read(Guid id, SqliteTransaction? transaction = null)
    {
        var snapshot = db.QuerySingleOrDefault<string>("SELECT snapshot FROM purchases WHERE id = @Id",
            new { Id = id.ToString("D") }, transaction);
        return snapshot is null ? null : Restore(snapshot);
    }

    private void Save(PurchaseOrder order, SqliteTransaction transaction) =>
        db.Execute("UPDATE purchases SET snapshot = @Snapshot WHERE id = @Id",
            new { Id = order.Id.ToString("D"), Snapshot = Snapshot(order) }, transaction);

    private static string Snapshot(PurchaseOrder order) => JsonSerializer.Serialize(PurchaseOrderResponse.From(order));

    private static PurchaseOrder Restore(string snapshot)
    {
        var order = JsonSerializer.Deserialize<PurchaseOrderResponse>(snapshot)!;
        var identity = order.Identity;
        return PurchaseOrder.Restore(order.Id, new PurchaseIdentity(identity.ClientRequestId, identity.ProductId,
                identity.SupplierSku, identity.Quantity, identity.UnitPrice, identity.Currency, identity.Provider),
            order.State, order.SupplierOrderId, order.ReceivedQuantity, order.Version, order.CreatedAt, order.UpdatedAt,
            order.Receipts.Select(r => new GoodsReceipt(r.ReceiptId, r.PurchaseOrderId, r.ProductId, r.Quantity, r.ReceivedAt)));
    }

    private static ProcurementRuleException Missing() => new("purchase_not_found", "Purchase order was not found.");
}
