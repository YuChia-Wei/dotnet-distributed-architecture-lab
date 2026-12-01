using InventoryControl.Applications.Queries;
using InventoryControl.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InventoryControl.Infrastructure.Applications.Repositories;

public sealed class InventoryItemQueryRepository(InventoryDbContext context) : IInventoryItemQueryRepository
{
    public Task<InventoryItemReadModel?> FindByProductIdAsync(Guid productId, CancellationToken cancellationToken = default)
        => context.InventoryItems.AsNoTracking()
            .Where(item => item.ProductId == productId)
            .Select(item => new InventoryItemReadModel(item.Id, item.ProductId, item.Stock))
            .SingleOrDefaultAsync(cancellationToken);
}
