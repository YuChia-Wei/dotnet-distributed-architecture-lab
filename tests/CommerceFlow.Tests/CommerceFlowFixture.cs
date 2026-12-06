using System.Data;
using System.Globalization;
using ArchPrecept.Contracts.Application;
using Dapper;
using InventoryControl.Applications.Queries;
using InventoryControl.Applications.Reservations;
using InventoryControl.Applications.UseCases;
using InventoryControl.Infrastructure.Applications.Repositories;
using InventoryControl.Infrastructure.Persistence;
using InventoryControl.WebApi.RequestContractConsumers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SaleOrders.Applications;
using SaleOrders.Applications.UseCases;
using SaleOrders.Infrastructure;
using SaleProducts.Applications.Dtos;
using SaleProducts.Applications.Queries;
using SaleProducts.Applications.UseCases;
using SaleProducts.Infrastructure.Repositories;
using Wolverine;

namespace CommerceFlow.Tests;

internal sealed class CommerceFlowFixture : IAsyncDisposable
{
    private readonly CommerceSqliteConnection products = new();
    private IHost? host;
    public CommerceSqliteConnection InventoryDatabase { get; } = new();
    public CommerceSqliteConnection OrdersDatabase { get; } = new();
    public IServiceScope CreateScope() => host!.Services.CreateScope();

    // SQLite returns TEXT for UUID and INTEGER/REAL for NUMERIC. Register these once
    // in this isolated test assembly so the production Dapper query can bind ProductDto.
    static CommerceFlowFixture()
    {
        SqlMapper.AddTypeHandler(new SqliteGuidHandler());
        SqlMapper.AddTypeHandler(new SqliteDecimalHandler());
    }

    private sealed class SqliteGuidHandler : SqlMapper.TypeHandler<Guid>
    {
        public override Guid Parse(object value) => Guid.Parse((string)value);
        public override void SetValue(IDbDataParameter parameter, Guid value) => parameter.Value = value;
    }

    private sealed class SqliteDecimalHandler : SqlMapper.TypeHandler<decimal>
    {
        public override decimal Parse(object value) => Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        public override void SetValue(IDbDataParameter parameter, decimal value) => parameter.Value = value;
    }

    public async Task StartAsync(CancellationToken ct)
    {
        await products.OpenAsync(ct);
        await OrdersDatabase.OpenAsync(ct);
        await InventoryDatabase.OpenAsync(ct);

        var schema = Path.Combine(AppContext.BaseDirectory, "Schema");
        await products.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(schema, "products.sql"), ct));
        await InventoryDatabase.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(schema, "inventory.sql"), ct));
        var ordersSchema = await File.ReadAllTextAsync(Path.Combine(schema, "orders.sql"), ct);
        await OrdersDatabase.ExecuteAsync(ordersSchema
            .Replace("BIGSERIAL PRIMARY KEY", "INTEGER PRIMARY KEY", StringComparison.Ordinal)
            .Replace("DEFAULT NOW()", "DEFAULT CURRENT_TIMESTAMP", StringComparison.Ordinal));

        host = new HostBuilder().UseWolverine(options =>
        {
            // Same-process InvokeAsync exercises the request/reply handler inline.
            options.Discovery.DisableConventionalDiscovery();
            options.Discovery.IncludeType<ReserveInventoryRequestContractHandler>();
            var services = options.Services;
            services.AddApplicationServices();
            services.AddInfrastructureServices(new ConfigurationBuilder().Build());
            services.AddSingleton<IDbConnection>(OrdersDatabase);
            services.AddSingleton(new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(InventoryDatabase).Options);
            services.AddScoped<InventoryDbContext>();
            services.AddScoped<IReserveInventoryUseCase, ReserveInventoryUseCase>();
            services.AddScoped<IInventoryReservationOutbox, PostgresInventoryReservationRepository>();
        }).Build();

        await host.StartAsync(ct);
    }

    public Task<CreateProductOutput> CreateProductAsync(string name, decimal price, CancellationToken ct)
    {
        var create = new CreateProductUseCase(new ProductDomainRepository(products));
        return create.ExecuteAsync(new CreateProductInput(name, "System flow", price), ct);
    }

    public Task<ProductDto> ReadProductAsync(Guid productId, CancellationToken ct)
    {
        var query = new ProductQueryService(new ProductQueryRepository(products));
        return new GetProductByIdUseCase(query).ExecuteAsync(new GetProductByIdInput(productId), ct);
    }

    public async Task InitializeStockAsync(Guid productId, int stock, CancellationToken ct)
    {
        using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>();
        var initialize = new InitProductStockUseCase(new InventoryItemDomainRepository(context, dispatcher),
            new InventoryItemQueryRepository(context));
        var result = await initialize.ExecuteAsync(new InitProductStockInput(productId, stock), ct);
        Assert.True(result.IsSuccess, result.ErrorMessage);
    }

    public async Task<int?> ReadStockAsync(Guid productId, CancellationToken ct)
    {
        using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var item = await new InventoryItemQueryRepository(context).FindByProductIdAsync(productId, ct);
        return item?.Stock;
    }

    public async Task<Result<PlaceOrderOutput>> PlaceAsync(PlaceOrderInput input, CancellationToken ct)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPlaceOrderUseCase>().ExecuteAsync(input, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            try
            {
                await host.StopAsync();
            }
            finally
            {
                host.Dispose();
            }
        }

        await InventoryDatabase.DisposeAsync();
        await OrdersDatabase.DisposeAsync();
        await products.DisposeAsync();
    }
}
