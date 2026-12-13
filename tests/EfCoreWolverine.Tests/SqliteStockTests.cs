using EfCoreWolverine.Application;
using EfCoreWolverine.Host;
using EfCoreWolverine.Infrastructure;
using InventoryControl.Domains;
using Lab.BoundedContextContracts.Inventory.IntegrationEvents;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace EfCoreWolverine.Tests;

/// <summary>Real handler and repository with a test-owned transaction and SQLite version counter.</summary>
public sealed class SqliteStockTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly InventoryItem item = new(Guid.NewGuid(), 10, DateTimeOffset.UnixEpoch);
    private readonly CancellationToken token = TestContext.Current.CancellationToken;

    private InventoryDbContext NewDb() => new(new DbContextOptionsBuilder<InventoryDbContext>()
        .UseSqlite(connection).Options);

    public async ValueTask InitializeAsync()
    {
        await connection.OpenAsync(token);
        await using var db = NewDb();
        // SQLite has no system xmin. Supply a changing token for EF's original-value predicate.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE inventory_items (
                id TEXT PRIMARY KEY, product_id TEXT UNIQUE NOT NULL,
                stock INTEGER NOT NULL CHECK(stock >= 0), xmin INTEGER NOT NULL DEFAULT 1
            );
            CREATE TRIGGER bump_version AFTER UPDATE OF stock ON inventory_items
            BEGIN
                UPDATE inventory_items SET xmin = OLD.xmin + 1 WHERE id = OLD.id;
            END;
            """, token);
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync(token);
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();

    [Theory]
    [InlineData(true, 8)]
    [InlineData(false, 10)]
    public async Task Given_ten_units_When_a_flushed_decrease_commits_or_rolls_back_Then_only_committed_stock_is_visible(
        bool commit, int expectedStock)
    {
        await using var db = NewDb();
        var publisher = Substitute.For<IStockEventPublisher>();
        var useCase = new DecreaseStockUseCase(new EfInventoryRepository(db), publisher, TimeProvider.System);
        await using var transaction = await db.Database.BeginTransactionAsync(token);

        await DecreaseStockHandler.Handle(new DecreaseStockRequested(item.Id, 2), useCase,
            NullLogger<DecreaseStockRequested>.Instance, token);
        (await db.SaveChangesAsync(token)).ShouldBe(1);
        (await db.InventoryItems.AsNoTracking().SingleAsync(token)).Stock.ShouldBe(8);
        if (commit) await transaction.CommitAsync(token);
        else await transaction.RollbackAsync(token);

        await using var reader = NewDb();
        (await reader.InventoryItems.SingleAsync(token)).Stock.ShouldBe(expectedStock);
        await publisher.Received(1).PublishAsync(Arg.Is<ProductStockDecreasedIntegrationEvent>(
            e => e.InventoryItemId == item.Id && e.CurrentStock == 8 && e.DecreasedQuantity == 2), token);
    }

    [Fact]
    public async Task Given_two_readers_When_the_second_writes_a_stale_version_Then_the_first_decrease_survives()
    {
        await using var first = NewDb();
        await using var second = NewDb();
        var original = await first.InventoryItems.SingleAsync(token);
        var stale = await second.InventoryItems.SingleAsync(token);
        original.DecreaseStock(2, DateTimeOffset.UnixEpoch);
        stale.DecreaseStock(3, DateTimeOffset.UnixEpoch);

        await first.SaveChangesAsync(token);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(token));
        await using var reader = NewDb();
        (await reader.InventoryItems.SingleAsync(token)).Stock.ShouldBe(8);
    }
}
