using InventoryControl.Domains;
using ArchPrecept.Contracts.Application;

namespace InventoryControl.Applications.Repositories;

/// <summary>
/// 庫存項目 Repository 介面
/// </summary>
public interface IInventoryItemDomainRepository : IAggregateRepository<InventoryItem, Guid>
{
}
