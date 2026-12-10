using ArchPrecept.Contracts.Domain;
using SaleProducts.Domains.DomainEvents;

namespace SaleProducts.Domains;

/// <summary>
/// 產品的 Aggregate Root
/// </summary>
public class Product : AggregateRoot<Guid>
{
    /// <summary>
    /// ctor (for ORM)
    /// </summary>
    private Product() { }

    public Product(string name, string description, decimal price, DateTimeOffset occurredOn)
    {
        ValidateProductData(name, description, price);
        this.Id = Guid.CreateVersion7(occurredOn);
        this.Name = name;
        this.Description = description;
        this.Price = price;

        this.AddDomainEvent(new ProductCreated(this.Id, this.Name, this.Price, occurredOn.UtcDateTime));
    }

    public string Name { get; private set; }
    public string Description { get; private set; }
    public decimal Price { get; private set; }

    public void Delete(DateTimeOffset occurredOn)
    {
        this.AddDomainEvent(new ProductDeleted(this.Id, occurredOn.UtcDateTime));
    }

    public void Update(string name, string description, decimal price, DateTimeOffset occurredOn)
    {
        ValidateProductData(name, description, price);
        this.Name = name;
        this.Description = description;
        this.Price = price;

        this.AddDomainEvent(new ProductUpdated(this.Id, this.Name, this.Description, this.Price, occurredOn.UtcDateTime));
    }

    private static void ValidateProductData(string name, string description, decimal price)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (price < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Price cannot be negative.");
        }
    }
}
