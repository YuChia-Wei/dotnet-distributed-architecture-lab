using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArchPrecept.Contracts.Application;
using InventoryControl.Applications.Receipts;
using InventoryControl.Consumer.Messaging;
using InventoryControl.Infrastructure.Applications.Repositories;
using InventoryControl.Infrastructure.Persistence;
using Lab.BoundedContextContracts.Procurement.IntegrationEvents;
using NSubstitute;
using Procurement.Applications;
using Procurement.Domains;
using Procurement.Infrastructure;

namespace Commerce.Testing;

internal sealed class ProcurementFlow : IDisposable
{
    private readonly Guid productId;
    private readonly SqlitePurchaseStore purchases = new();
    private readonly Queue<GoodsReceived> queue = new();
    private readonly HashSet<Guid> queuedReceipts = [];
    private readonly HttpClient http;
    private readonly SupplierEndpoint endpoint;
    private readonly HttpSupplierGateway gateway;
    private readonly ApplyGoodsReceiptUseCase applyReceipt;

    public ProcurementFlow(Guid productId, InventoryDbContext inventory, bool loseSubmissionResponse = false)
    {
        this.productId = productId;
        endpoint = new SupplierEndpoint(loseSubmissionResponse);
        http = new HttpClient(endpoint) { BaseAddress = new Uri("http://supplier.test/") };
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient("supplier-direct").Returns(http);
        gateway = new HttpSupplierGateway(clients);
        applyReceipt = new ApplyGoodsReceiptUseCase(new PostgresInventoryGoodsReceiptStore(inventory, Substitute.For<IDomainEventDispatcher>()), TimeProvider.System);
    }

    public Guid ClientRequestId { get; } = Guid.NewGuid();

    public IReadOnlyList<(HttpMethod Method, string Path)> SupplierRequests => endpoint.Requests;

    public Task<SupplierQuoteResponse> QuoteAsync(CancellationToken ct = default) =>
        new QuoteSupplierUseCase(gateway).ExecuteAsync(new QuoteSupplierInput("direct", "REAL-001"), ct);

    public Task<CreatePurchaseOutput> CreateAsync(SupplierQuoteResponse quote, int quantity, CancellationToken ct = default) =>
        new CreatePurchaseUseCase(purchases, purchases, gateway, TimeProvider.System).ExecuteAsync(new CreatePurchaseInput(
            new PurchaseIdentity(ClientRequestId, productId, quote.Sku, quantity, quote.UnitPrice, quote.Currency, "direct")), ct);

    public Task<PurchaseOrderResponse> ReconcileAsync(Guid purchaseOrderId, CancellationToken ct = default) =>
        new ReconcilePurchaseUseCase(purchases, purchases, gateway, TimeProvider.System).ExecuteAsync(new ReconcilePurchaseInput(purchaseOrderId), ct);

    public Task<ReceiveGoodsOutput> ReceiveAsync(Guid purchaseOrderId, Guid receiptId, int quantity, CancellationToken ct = default) =>
        new ReceiveGoodsUseCase(purchases, TimeProvider.System).ExecuteAsync(new ReceiveGoodsInput(purchaseOrderId, receiptId, quantity), ct);

    public Task<PurchaseOrder?> ReloadAsync(Guid purchaseOrderId, CancellationToken ct = default) =>
        purchases.FindByIdAsync(purchaseOrderId, ct);

    // Reading committed serialized messages models the relay boundary. The test controls delivery
    // explicitly, including duplicates, independently of whether Procurement accepted a receipt.
    public int EnqueueCommittedReceipts()
    {
        var added = 0;
        foreach (var json in purchases.ReadReceiptMessages())
        {
            var receipt = JsonSerializer.Deserialize<GoodsReceived>(json)!;
            if (queuedReceipts.Add(receipt.ReceiptId))
            {
                queue.Enqueue(receipt);
                added++;
            }
        }
        return added;
    }

    public async Task<GoodsReceived> DeliverNextAsync(CancellationToken ct = default)
    {
        var message = queue.Peek();
        await new GoodsReceivedHandler().HandleAsync(message, applyReceipt, ct);
        return queue.Dequeue();
    }

    public void Redeliver(GoodsReceived delivered) => queue.Enqueue(delivered);

    public void Dispose()
    {
        http.Dispose();
        purchases.Dispose();
    }

    // The supplier is external to this application. Keep its recorded order available for a GET
    // when the response to the original POST is lost.
    private sealed class SupplierEndpoint(bool loseSubmissionResponse) : HttpMessageHandler
    {
        private SubmittedOrder? recorded;

        public List<(HttpMethod Method, string Path)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add((request.Method, path));
            if (request.Method == HttpMethod.Get && path == "/supplier/catalog/REAL-001")
                return JsonResponse(new { sku = "REAL-001", name = "Widget", unitPrice = 100m, currency = "TWD", origin = "sandbox" });

            if (request.Method == HttpMethod.Post && path == "/supplier/orders")
            {
                recorded = await request.Content!.ReadFromJsonAsync<SubmittedOrder>(ct)
                    ?? throw new InvalidOperationException("Missing supplier submission.");
                if (loseSubmissionResponse)
                    throw new HttpRequestException("Supplier response was lost after recording the order.");
                return Accepted(recorded);
            }
            if (recorded is not null && request.Method == HttpMethod.Get &&
                path == $"/supplier/orders/by-client-request/{recorded.ClientRequestId:D}")
                return Accepted(recorded);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Accepted(SubmittedOrder order) => JsonResponse(new
        {
            order.ClientRequestId, order.Sku, order.Quantity, order.UnitPrice, order.Currency,
            supplierOrderId = "vendor-42", status = "accepted", origin = "sandbox"
        });

        private static HttpResponseMessage JsonResponse(object body) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        private sealed record SubmittedOrder(Guid ClientRequestId, string Sku, int Quantity, decimal UnitPrice, string Currency);
    }
}
