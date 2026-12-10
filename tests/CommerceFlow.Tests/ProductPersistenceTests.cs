using Dapper;
using SaleProducts.Applications.UseCases;
using SaleProducts.Domains;
using SaleProducts.Infrastructure.Repositories;

namespace CommerceFlow.Tests;

public sealed class ProductPersistenceTests
{
    [Fact]
    public async Task Given_a_stored_product_when_updated_and_deleted_then_the_existing_row_is_versioned_and_soft_deleted()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new CommerceSqliteConnection();
        await db.OpenAsync(ct);
        var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema", "products.sql"), ct);
        await db.ExecuteAsync(schema);
        var repository = new ProductDomainRepository(db);
        var clock = TimeProvider.System;
        var created = await new CreateProductUseCase(repository, clock)
            .ExecuteAsync(new CreateProductInput("Coffee", "Whole beans", 15m), ct);

        await new UpdateProductUseCase(repository, clock)
            .ExecuteAsync(new UpdateProductInput(created.Id, "Dark roast", "Ground", 18m), ct);

        var reloaded = Assert.IsType<Product>(await repository.FindByIdAsync(created.Id, ct));
        Assert.Equal(created.Id, reloaded.Id);
        Assert.Equal(("Dark roast", "Ground", 18m), (reloaded.Name, reloaded.Description, reloaded.Price));
        Assert.Equal(2, reloaded.Version);
        Assert.Empty(reloaded.DomainEvents);

        await new DeleteProductUseCase(repository, clock).ExecuteAsync(new DeleteProductInput(created.Id), ct);

        Assert.Null(await repository.FindByIdAsync(created.Id, ct));
        var deletedVersion = await db.QuerySingleAsync<int>(
            "SELECT version FROM products WHERE id = @Id AND isdeleted = true", new { created.Id });
        Assert.Equal(3, deletedVersion);
    }
}
