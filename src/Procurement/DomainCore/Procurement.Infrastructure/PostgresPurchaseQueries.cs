using System.Data;
using Dapper;
using Npgsql;
using Procurement.Applications;

namespace Procurement.Infrastructure;

/// <summary>在相同的 PostgreSQL 快照中讀取採購及收貨事實並回傳唯讀投影。</summary>
public sealed class PostgresPurchaseQueries(NpgsqlDataSource dataSource) : IPurchaseOrderQueries
{
    /// <inheritdoc />
    public async Task<PurchaseOrderResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await PostgresPurchaseReader.ReadByIdAsync(dataSource, id, cancellationToken);
        return order is null ? null : PurchaseOrderResponse.From(order);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PurchaseOrderResponse>> RecentAsync(int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT id FROM procurement_purchase_orders ORDER BY created_at DESC, id DESC LIMIT @Limit",
            new { Limit = Math.Clamp(limit, 1, 100) }, transaction, cancellationToken: cancellationToken));
        var result = new List<PurchaseOrderResponse>();
        foreach (var id in ids)
        {
            var order = await PostgresPurchaseReader.LoadByIdAsync(connection, id, transaction, false, cancellationToken);
            if (order is not null) result.Add(PurchaseOrderResponse.From(order));
        }
        await transaction.CommitAsync(cancellationToken);
        return result.AsReadOnly();
    }
}
