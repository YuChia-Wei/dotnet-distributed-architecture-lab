# Test execution profiles

Ordinary `dotnet test` runs are the deterministic default. Tests that only parse RabbitMQ or Kafka configuration, use Wolverine in-memory transports, use mocks, or use in-memory repositories remain part of that default profile.

Tests that open a connection to PostgreSQL, RabbitMQ, Kafka, or another service outside the test process must:

1. use the `ExternalIntegration` category;
2. use an opt-in test attribute that reports the test as skipped when its prerequisites are absent;
3. document every required environment variable without committing credentials;
4. clean up only data uniquely created by that test.

## Four-context business flows

Run the SQLite and in-process messaging suite from the repository root. Each test owns its databases. The deterministic suite requires the .NET SDK and restored NuGet packages.

```powershell
dotnet test tests/CommerceFlow.Tests/CommerceFlow.Tests.csproj -c Release
```

Follow the quantities, operation IDs, rejection conditions and per-step assertions in the [commerce operation dependency test spec](../.dev/specs/tests/cross-domain/commerce-operation-dependencies.test-spec.md). The same product passes from supplier receipt to available inventory to a persisted sales order. Real PostgreSQL locking and Kafka delivery have their own profiles.

## External database and messaging profiles

The Inventory PostgreSQL profile is enabled explicitly in PowerShell:

```powershell
$env:RUN_EXTERNAL_INTEGRATION_TESTS = "true"
$env:INVENTORY_TEST_POSTGRES_CONNECTION_STRING = "Host=localhost;Port=5435;Database=inventory_db;Username=user;Password=<local-secret>"
dotnet test tests/InventoryControl.Tests/InventoryControl.Tests.csproj --filter "Category=ExternalIntegration"
```

Inventory EF Core tests create a unique schema inside the selected PostgreSQL database, apply the checked-in Inventory initialization SQL to it and drop only that schema during cleanup. The test role therefore needs schema creation permission. Existing public tables and outbox rows are not test cleanup targets. Product hosts still require the migrations documented in `.dev/operations/mq-topology.md`. The opted-in profile covers EF mapping/query persistence, reservation replay and concurrency, stock/outbox atomicity and rollback, expected-stock conflicts, relay identity/retry/parking and retention. Without the opt-in, all such tests are reported as skipped and remain non-passing external evidence.

Without both environment variables, the external test is skipped. A skipped external test is not passing evidence for PostgreSQL locking, reservation/outbox atomicity, or rollback behavior; release or reconstruction gates that require this evidence remain open until an opted-in run passes.

The Orders event-store test uses a dedicated PostgreSQL database and creates a unique schema with the checked-in Orders initialization SQL. The role must be able to create schemas. It loads an existing event payload, commits a shipment through the repository, and verifies that a stale writer retains its pending event. The test drops its own schema after execution.

```powershell
$env:RUN_EXTERNAL_INTEGRATION_TESTS = "true"
$env:ORDERS_TEST_POSTGRES_CONNECTION_STRING = "Host=localhost;Database=orders_test;Username=user;Password=<local-secret>"
dotnet test tests/SaleOrders.Tests/SaleOrders.Tests.csproj --filter "Category=ExternalIntegration"
```

The separate [EF Core + Wolverine sample](../samples/EfCoreWolverine/README.md) uses
`EF_SAMPLE_POSTGRES`, `EF_SAMPLE_KAFKA`, and the same
`RUN_EXTERNAL_INTEGRATION_TESTS=true` opt-in. Its tests exercise real Kafka delivery,
EF/Wolverine transaction enrollment, rollback after SQL flush, inbox redelivery
deduplication, and PostgreSQL optimistic concurrency. Use the sample's dedicated
Compose database; the fixture owns only its seeded rows, unique message schema,
topics and consumer groups.
