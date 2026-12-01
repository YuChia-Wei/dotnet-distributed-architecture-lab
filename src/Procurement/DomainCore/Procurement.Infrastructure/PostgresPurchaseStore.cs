using System.Text.Json;
using System.Data;
using Dapper;
using Lab.BoundedContextContracts.Procurement.IntegrationEvents;
using Npgsql;
using Procurement.Applications;
using Procurement.Domains;

namespace Procurement.Infrastructure;

/// <summary>以 PostgreSQL 提交採購聚合、收貨身分及同交易來源 outbox。</summary>
public sealed class PostgresPurchaseStore(NpgsqlDataSource dataSource) :
    IPurchaseOrderRepository, IPurchaseCreationCommitter,
    IPurchaseSubmissionCommitter, IGoodsReceiptCommitter
{
    /// <inheritdoc />
    public async Task<CreateCommittedPurchase> CreateOrGetAsync(PurchaseOrder candidate, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        const string insert = """
            INSERT INTO procurement_purchase_orders
            (id,client_request_id,product_id,supplier_sku,quantity,unit_price,currency,provider,
             state,supplier_order_id,received_quantity,version,created_at,updated_at)
            VALUES (@Id,@ClientRequestId,@ProductId,@SupplierSku,@Quantity,@UnitPrice,@Currency,@Provider,
                    @State,NULL,0,0,@CreatedAt,@CreatedAt)
            ON CONFLICT (client_request_id) DO NOTHING
            """;
        var count = await connection.ExecuteAsync(new CommandDefinition(insert, new
        {
            candidate.Id,
            candidate.Identity.ClientRequestId,
            candidate.Identity.ProductId,
            candidate.Identity.SupplierSku,
            candidate.Identity.Quantity,
            candidate.Identity.UnitPrice,
            candidate.Identity.Currency,
            candidate.Identity.Provider,
            State = candidate.State.ToString(),
            candidate.CreatedAt
        }, cancellationToken: cancellationToken));
        // ON CONFLICT may wait for another creator. Start the read snapshot afterward.
        await using var readTransaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var order = await PostgresPurchaseReader.LoadByClientRequestAsync(connection, candidate.Identity.ClientRequestId, readTransaction, cancellationToken)
            ?? throw new InvalidOperationException("Committed purchase order could not be loaded.");
        await readTransaction.CommitAsync(cancellationToken);
        return new CreateCommittedPurchase(order, count == 1);
    }

    /// <inheritdoc />
    public Task<PurchaseOrder?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => PostgresPurchaseReader.ReadByIdAsync(dataSource, id, cancellationToken);

    /// <inheritdoc />
    public Task<PurchaseOrder> ApplyOutcomeAsync(Guid id, SupplierOrderOutcome outcome,
        CancellationToken cancellationToken) => ChangeSubmissionAsync(id,
        order => order.ApplySupplierOutcome(outcome.Accepted, outcome.SupplierOrderId, DateTimeOffset.UtcNow), cancellationToken);

    /// <inheritdoc />
    public Task<PurchaseOrder> MarkUnknownAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeSubmissionAsync(id, order => order.MarkUnknown(DateTimeOffset.UtcNow), cancellationToken);

    private async Task<PurchaseOrder> ChangeSubmissionAsync(Guid id, Action<PurchaseOrder> decide,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var order = await PostgresPurchaseReader.LoadByIdAsync(connection, id, transaction, true, cancellationToken)
            ?? throw new ProcurementRuleException("purchase_not_found", "Purchase order was not found.");
        var oldVersion = order.Version;
        decide(order);
        if (order.Version != oldVersion)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE procurement_purchase_orders SET state=@State,supplier_order_id=@SupplierOrderId,
                    version=@Version,updated_at=@UpdatedAt WHERE id=@Id
                """, new { order.Id, State = order.State.ToString(), order.SupplierOrderId, order.Version, order.UpdatedAt },
                transaction, cancellationToken: cancellationToken));
        }
        await transaction.CommitAsync(cancellationToken);
        return order;
    }

    /// <inheritdoc />
    public async Task<ReceiptCommitResult> CommitAsync(Guid purchaseOrderId, Guid receiptId,
        Func<PurchaseOrder, ReceiptCommitResult> decide, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var order = await PostgresPurchaseReader.LoadByIdAsync(connection, purchaseOrderId, transaction, true, cancellationToken)
            ?? throw new ProcurementRuleException("purchase_not_found", "Purchase order was not found.");

        // The receipt key is global. A replay on a different order must not be mistaken for a fresh receipt.
        var priorOwner = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT purchase_order_id FROM procurement_receipts WHERE receipt_id=@ReceiptId",
            new { ReceiptId = receiptId }, transaction, cancellationToken: cancellationToken));
        if (priorOwner is not null && priorOwner != purchaseOrderId)
            throw new ProcurementRuleException("receipt_identity_conflict", "ReceiptId already belongs to a different order.");

        var result = decide(order);
        if (!result.Created)
        {
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE procurement_purchase_orders SET state=@State,received_quantity=@ReceivedQuantity,
                    version=@Version,updated_at=@UpdatedAt WHERE id=@Id
                """, new { order.Id, State = order.State.ToString(), order.ReceivedQuantity, order.Version, order.UpdatedAt },
                transaction, cancellationToken: cancellationToken));
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO procurement_receipts(receipt_id,purchase_order_id,product_id,quantity,received_at)
                VALUES (@ReceiptId,@PurchaseOrderId,@ProductId,@Quantity,@ReceivedAt)
                """, result.Receipt, transaction, cancellationToken: cancellationToken));
            var message = new GoodsReceived(result.Receipt.ReceiptId, result.Receipt.PurchaseOrderId,
                result.Receipt.ProductId, result.Receipt.Quantity, result.Receipt.ReceivedAt);
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO procurement_outbox(id,partition_key,payload)
                VALUES (@Id,@PartitionKey,CAST(@Payload AS jsonb))
                """, new { Id = receiptId, PartitionKey = order.Identity.ProductId.ToString("N"),
                    Payload = JsonSerializer.Serialize(message) }, transaction, cancellationToken: cancellationToken));
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new ProcurementRuleException("receipt_identity_conflict", "ReceiptId already has different contents.");
        }
    }
}
