using System.Data;
using Dapper;
using SaleProducts.Domains;

namespace SaleProducts.Tests;

public sealed class ProductMaterializationTests
{
    [Fact]
    public void Given_a_stored_product_when_dapper_materializes_it_then_identity_version_and_state_are_restored_without_events()
    {
        var id = Guid.NewGuid();
        using var table = new DataTable();
        table.Columns.Add("id", typeof(Guid));
        table.Columns.Add("name", typeof(string));
        table.Columns.Add("description", typeof(string));
        table.Columns.Add("price", typeof(decimal));
        table.Columns.Add("isdeleted", typeof(bool));
        table.Columns.Add("version", typeof(int));
        table.Rows.Add(id, "Coffee", "Whole beans", 15m, false, 3);
        using var reader = table.CreateDataReader();
        reader.Read();

        var product = reader.GetRowParser<Product>()(reader);

        Assert.Equal(id, product.Id);
        Assert.Equal(3, product.Version);
        Assert.Equal("Coffee", product.Name);
        Assert.Equal("Whole beans", product.Description);
        Assert.Equal(15m, product.Price);
        Assert.Empty(product.DomainEvents);
    }
}
