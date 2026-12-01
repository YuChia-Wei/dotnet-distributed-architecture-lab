using System.Data;
using Dapper;
using Npgsql;
using Procurement.Domains;

namespace Procurement.Infrastructure;

/// <summary>從呼叫端指定的交易還原採購及收貨明細，供命令和查詢共用。</summary>
internal static class PostgresPurchaseReader
{
    static PostgresPurchaseReader() => DefaultTypeMap.MatchNamesWithUnderscores = true;

    internal static async Task<PurchaseOrder?> ReadByIdAsync(NpgsqlDataSource dataSource, Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var order = await LoadByIdAsync(connection, id, transaction, false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return order;
    }

    internal static async Task<PurchaseOrder?> LoadByClientRequestAsync(NpgsqlConnection connection, Guid clientRequestId,
        NpgsqlTransaction? transaction, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<PurchaseRow>(new CommandDefinition(
            "SELECT * FROM procurement_purchase_orders WHERE client_request_id=@ClientRequestId",
            new { ClientRequestId = clientRequestId }, transaction, cancellationToken: cancellationToken));
        return row is null ? null : await RestoreAsync(connection, row, transaction, cancellationToken);
    }

    internal static async Task<PurchaseOrder?> LoadByIdAsync(NpgsqlConnection connection, Guid id,
        NpgsqlTransaction? transaction, bool forUpdate, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<PurchaseRow>(new CommandDefinition(
            "SELECT * FROM procurement_purchase_orders WHERE id=@Id" + (forUpdate ? " FOR UPDATE" : ""),
            new { Id = id }, transaction, cancellationToken: cancellationToken));
        return row is null ? null : await RestoreAsync(connection, row, transaction, cancellationToken);
    }

    private static async Task<PurchaseOrder> RestoreAsync(NpgsqlConnection connection, PurchaseRow row,
        NpgsqlTransaction? transaction, CancellationToken cancellationToken)
    {
        var receiptRows = await connection.QueryAsync<ReceiptRow>(new CommandDefinition(
            "SELECT * FROM procurement_receipts WHERE purchase_order_id=@Id ORDER BY received_at,receipt_id",
            new { row.Id }, transaction, cancellationToken: cancellationToken));
        var receipts = receiptRows.Select(receipt => new GoodsReceipt(receipt.ReceiptId, receipt.PurchaseOrderId,
            receipt.ProductId, receipt.Quantity, new DateTimeOffset(DateTime.SpecifyKind(receipt.ReceivedAt, DateTimeKind.Utc))));
        return PurchaseOrder.Restore(row.Id,
            new PurchaseIdentity(row.ClientRequestId, row.ProductId, row.SupplierSku, row.Quantity,
                row.UnitPrice, row.Currency, row.Provider),
            Enum.Parse<PurchaseOrderState>(row.State, false), row.SupplierOrderId,
            row.ReceivedQuantity, row.Version,
            new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)),
            new DateTimeOffset(DateTime.SpecifyKind(row.UpdatedAt, DateTimeKind.Utc)), receipts);
    }

    private sealed class PurchaseRow
    {
        public Guid Id { get; set; }
        public Guid ClientRequestId { get; set; }
        public Guid ProductId { get; set; }
        public string SupplierSku { get; set; } = "";
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string Currency { get; set; } = "";
        public string Provider { get; set; } = "";
        public string State { get; set; } = "";
        public string? SupplierOrderId { get; set; }
        public int ReceivedQuantity { get; set; }
        public int Version { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    private sealed class ReceiptRow
    {
        public Guid ReceiptId { get; set; }
        public Guid PurchaseOrderId { get; set; }
        public Guid ProductId { get; set; }
        public int Quantity { get; set; }
        public DateTime ReceivedAt { get; set; }
    }
}
