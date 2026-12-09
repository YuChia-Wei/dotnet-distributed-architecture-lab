using ArchPrecept.Contracts.Application;
using Moq;
using SaleProducts.Applications.Dtos;
using SaleProducts.Applications.Queries;
using SaleProducts.Applications.UseCases;
using SaleProducts.Domains;
using SaleProducts.Domains.DomainEvents;

namespace SaleProducts.Tests;

/// <summary>
/// 驗證 Product use case 的行為測試。
/// </summary>
public class ProductUseCasesTests
{
    [Fact]
    public async Task ProductCommands_RecordTheTimeOfEachOperation()
    {
        var createdAt = new DateTimeOffset(2026, 1, 5, 12, 0, 0, TimeSpan.Zero);
        var updatedAt = createdAt.AddHours(2);
        var deletedAt = createdAt.AddDays(1);
        var clock = new Mock<TimeProvider>();
        clock.SetupSequence(c => c.GetUtcNow()).Returns(createdAt).Returns(updatedAt).Returns(deletedAt);
        var repository = new FakeProductRepository();
        var cancellation = TestContext.Current.CancellationToken;

        var created = await new CreateProductUseCase(repository, clock.Object)
            .ExecuteAsync(new CreateProductInput("N", "D", 1m), cancellation);
        await new UpdateProductUseCase(repository, clock.Object)
            .ExecuteAsync(new UpdateProductInput(created.Id, "Updated", "D", 2m), cancellation);
        await new DeleteProductUseCase(repository, clock.Object)
            .ExecuteAsync(new DeleteProductInput(created.Id), cancellation);

        var product = Assert.IsType<Product>(await repository.FindByIdAsync(created.Id, cancellation));
        Assert.Collection(product.DomainEvents,
            e => Assert.Equal(createdAt.UtcDateTime, Assert.IsType<ProductCreated>(e).OccurredOn),
            e => Assert.Equal(updatedAt.UtcDateTime, Assert.IsType<ProductUpdated>(e).OccurredOn),
            e => Assert.Equal(deletedAt.UtcDateTime, Assert.IsType<ProductDeleted>(e).OccurredOn));
        Assert.Equal(3, repository.SaveCalls);
        clock.Verify(c => c.GetUtcNow(), Times.Exactly(3));
    }

    /// <summary>
    /// 驗證取得所有產品 use case 會委派給 query service。
    /// </summary>
    [Fact]
    public async Task GetAllProductsUseCase_UsesQueryService()
    {
        var service = new FakeProductQueryService
        {
            All = new List<ProductDto>
            {
                new(Guid.NewGuid(), "A", "B", 1m)
            }
        };
        var useCase = new GetAllProductsUseCase(service);

        var result = await useCase.ExecuteAsync(new GetAllProductsInput(), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(1, service.GetAllCalls);
    }

    /// <summary>
    /// 驗證取得單一產品 use case 在找不到資料時會拋出例外。
    /// </summary>
    [Fact]
    public async Task GetProductByIdUseCase_Throws_WhenByIdNotFound()
    {
        var service = new FakeProductQueryService();
        var useCase = new GetProductByIdUseCase(service);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            useCase.ExecuteAsync(new GetProductByIdInput(Guid.NewGuid()), CancellationToken.None));
    }

    /// <summary>
    /// 提供 Product use case 測試使用的假儲存庫。
    /// </summary>
    private sealed class FakeProductRepository : IAggregateRepository<Product, Guid>
    {
        private readonly Dictionary<Guid, Product> _products = new();

        /// <summary>
        /// 取得儲存動作被呼叫的次數。
        /// </summary>
        public int SaveCalls { get; private set; }

        /// <summary>
        /// 依識別碼查詢產品。
        /// </summary>
        /// <param name="id">產品識別碼。</param>
        /// <param name="cancellationToken">取消權杖。</param>
        /// <returns>查詢到的產品；若不存在則為 <see langword="null"/>。</returns>
        public Task<Product?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _products.TryGetValue(id, out var product);
            return Task.FromResult(product);
        }

        /// <summary>
        /// 保存單一產品。
        /// </summary>
        /// <param name="entity">要保存的產品。</param>
        /// <param name="cancellationToken">取消權杖。</param>
        public Task SaveAsync(Product entity, CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            _products[entity.Id] = entity;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 提供 Product query use case 測試使用的假查詢服務。
    /// </summary>
    private sealed class FakeProductQueryService : IProductQueryService
    {
        /// <summary>
        /// 取得或設定全部產品查詢結果。
        /// </summary>
        public IReadOnlyList<ProductDto> All { get; set; } = Array.Empty<ProductDto>();

        /// <summary>
        /// 取得查詢全部產品被呼叫的次數。
        /// </summary>
        public int GetAllCalls { get; private set; }

        /// <summary>
        /// 取得全部產品資料。
        /// </summary>
        /// <param name="cancellationToken">取消權杖。</param>
        /// <returns>產品 DTO 清單。</returns>
        public Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            GetAllCalls++;
            return Task.FromResult(All);
        }

        /// <summary>
        /// 依識別碼取得產品資料。
        /// </summary>
        /// <param name="id">產品識別碼。</param>
        /// <param name="cancellationToken">取消權杖。</param>
        /// <returns>產品 DTO；此測試替身固定回傳 <see langword="null"/>。</returns>
        public Task<ProductDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<ProductDto?>(null);
    }
}
