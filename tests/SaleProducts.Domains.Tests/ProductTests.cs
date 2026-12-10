using Xunit;
using SaleProducts.Domains.DomainEvents;

namespace SaleProducts.Domains.Tests;

public class ProductTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 9, 15, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void Ctor_SetsFields_and_Raises_ProductCreated()
    {
        var product = new Product("Name", "Desc", 10m, CreatedAt);

        Assert.Equal("Name", product.Name);
        Assert.Equal("Desc", product.Description);
        Assert.Equal(10m, product.Price);
        var created = Assert.IsType<ProductCreated>(Assert.Single(product.DomainEvents));
        Assert.Equal(CreatedAt.UtcDateTime, created.OccurredOn);
        Assert.Equal(DateTimeKind.Utc, created.OccurredOn.Kind);
    }

    [Fact]
    public void Update_ChangesFields_and_Raises_ProductUpdated()
    {
        var product = new Product("A", "B", 1m, CreatedAt);

        var updatedAt = CreatedAt.AddHours(1);
        product.Update("A2", "B2", 2m, updatedAt);

        Assert.Equal("A2", product.Name);
        Assert.Equal("B2", product.Description);
        Assert.Equal(2m, product.Price);
        var updated = Assert.Single(product.DomainEvents.OfType<ProductUpdated>());
        Assert.Equal(updatedAt.UtcDateTime, updated.OccurredOn);
    }

    [Fact]
    public void Delete_Raises_ProductDeleted()
    {
        var product = new Product("A", "B", 1m, CreatedAt);
        product.ClearDomainEvents();

        var deletedAt = CreatedAt.AddHours(2);
        product.Delete(deletedAt);

        var deleted = Assert.IsType<ProductDeleted>(Assert.Single(product.DomainEvents));
        Assert.Equal(deletedAt.UtcDateTime, deleted.OccurredOn);
    }

    [Theory]
    [InlineData("", "Desc", 1)]
    [InlineData("Name", "", 1)]
    [InlineData("Name", "Desc", -1)]
    public void Ctor_InvalidInput_Throws(string name, string description, decimal price)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Product(name, description, price, CreatedAt));
    }

    [Theory]
    [InlineData("", "Desc", 1)]
    [InlineData("Name", "", 1)]
    [InlineData("Name", "Desc", -1)]
    public void Update_InvalidInput_Throws(string name, string description, decimal price)
    {
        var product = new Product("A", "B", 1m, CreatedAt);

        product.ClearDomainEvents();

        Assert.ThrowsAny<ArgumentException>(() => product.Update(name, description, price, CreatedAt.AddHours(1)));

        Assert.Equal(("A", "B", 1m), (product.Name, product.Description, product.Price));
        Assert.Empty(product.DomainEvents);
    }
}
