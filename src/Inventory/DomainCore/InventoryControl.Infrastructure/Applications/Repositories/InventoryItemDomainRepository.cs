using InventoryControl.Applications.Repositories;
using InventoryControl.Domains;
using InventoryControl.Infrastructure.Persistence;
using ArchPrecept.Contracts.Application;
using Microsoft.EntityFrameworkCore;

namespace InventoryControl.Infrastructure.Applications.Repositories;

public sealed class InventoryItemDomainRepository(InventoryDbContext context, IDomainEventDispatcher dispatcher)
    : IInventoryItemDomainRepository
{
    public Task<InventoryItem?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => context.InventoryItems.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task SaveAsync(InventoryItem entity, CancellationToken cancellationToken = default)
    {
        try
        {
            if (context.Entry(entity).State == EntityState.Detached)
            {
                if (await context.InventoryItems.AnyAsync(item => item.Id == entity.Id, cancellationToken))
                {
                    context.InventoryItems.Attach(entity);
                    context.Entry(entity).Property(item => item.Stock).IsModified = true;
                }
                else
                {
                    context.InventoryItems.Add(entity);
                }
            }

            await context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }

        await dispatcher.DispatchAsync(entity.DomainEvents, cancellationToken);
    }
}
