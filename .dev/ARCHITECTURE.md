# Architecture

This document describes the current architecture of `dotnet-mq-arch-lab` as supported by source and deployment evidence. Reusable .NET backend guidance lives under `.ai/core/knowledge/dotnet/`; framework examples are not product facts.

## System Overview

The repository is a distributed commerce lab composed of Products, Orders, Inventory, and Procurement bounded contexts. SupplierSandbox and SupplierMock are external-system lab samples, not additional business bounded contexts. It uses:

- Domain-Driven Design
- Clean Architecture
- CQRS-oriented application boundaries
- ports and adapters / Hexagonal view
- message-oriented bounded-context integration
- context-specific aggregate persistence, including event sourcing for Orders
- Wolverine durable Outbox/Inbox messaging at configured runtime adapters

## Bounded Contexts

| Context | Source root | Domain namespace | Primary aggregate | Hosts |
| --- | --- | --- | --- | --- |
| Products | `src/Product/` | `SaleProducts.Domains` | `Product` | `SaleProducts.WebApi`, `SaleProducts.Consumer` |
| Orders | `src/Order/` | `SaleOrders.Domains` | `Order` | `SaleOrders.WebApi`, `SaleOrders.Consumer` |
| Inventory | `src/Inventory/` | `InventoryControl.Domains` | `InventoryItem` | `InventoryControl.WebApi`, `InventoryControl.Consumer` |
| Procurement | `src/Procurement/` | `Procurement.Domains` | `PurchaseOrder` | `Procurement.WebApi` |

Shared boundaries:

- `src/BC-Contracts/` owns cross-context request/reply contracts and integration events.
- The four business contexts use the ArchPrecept Domain, Application and messaging packages for applicable contracts. `src/BuildingBlocks/Lab.BuildingBlocks.Integrations/` owns the lab’s transport configuration and diagnostic messages. Cross-context payload types and their serialization remain producer-owned.
- `src/Shared/Lab.SharedKernel/` is currently an empty placeholder project for deliberately shared domain concepts; it owns no implemented concepts yet.

## Context Project Shape

Products, Orders, and Inventory follow this physical shape:

```text
<Context>/
  DomainCore/
    *.Domains/
    *.Applications/
    *.Infrastructure/
  Presentation/
    *.WebApi/
    *.Consumer/
```

- Domain project owns aggregates, entities, value objects, domain events, and invariants.
- Application project owns use-case ports, orchestration, query services, gateways, and repository ports.
- Infrastructure project adapts persistence, messaging, and external collaboration.
- Web API and Consumer projects are inbound adapters and composition roots.
- Procurement has Domain, Application, Infrastructure, and Web API projects, but no Procurement Consumer. Its Web API hosts the receipt outbox relay. `SupplierSandbox.WebApi` and `SupplierMock.WebApi` under `samples/` simulate the external supplier; neither owns Procurement business state.

## Application Boundaries

- HTTP controllers depend on explicit `I<Operation>UseCase` ports and invoke `ExecuteAsync`.
- Query use cases/services expose read behavior without moving domain mutation into controllers.
- Message handlers belong at message-oriented entry points and delegate business work to application use cases.
- Application code should depend on project-owned ports; Wolverine-specific behavior belongs in adapters/composition unless an existing compatibility boundary requires otherwise.

Current use cases include product create/update/delete/query, order place/ship/deliver/cancel/query, and inventory initialize/increase/decrease/restock/query behavior.
Procurement adds supplier quote, purchase creation and lookup, uncertain-submission reconciliation, and goods receipt. A purchase accepted by the supplier does not itself increase Inventory stock.

## Persistence

- Products, Orders, and Procurement use Dapper + Npgsql. Inventory uses EF Core + the Npgsql provider. Each business context has its own PostgreSQL database.
- Products and Inventory inherit `AggregateRoot<Guid>`. Procurement implements `IAggregateRoot<Guid>` and represents purchase identity with `IValueObject`. Orders alone uses `ArchPrecept.Contracts.Domain.EventSourcing`. Its Dapper adapter replays persisted events in stream order and confirms the version through `IESAggregateRoot<Guid>` after the PostgreSQL transaction commits. It then dispatches the saved events.
- Orders atomically commits domain events, read model state, and its source outbox. Inventory exposes capability-specific outbox ports rather than a generic Unit of Work: `IInventoryReservationOutbox` atomically commits reservation outcome/state/event, while `IInventoryStockOutbox` atomically commits decrease/increase/restock state and event with an expected-stock concurrency check. Database transaction/UoW mechanics remain private Infrastructure details.
- Source-outbox relays are Infrastructure adapters: they do not decide event meaning. They publish the producer-created contract with stable delivery metadata and bounded retry/park behavior.
- Inventory Infrastructure owns the EF model and maps the existing lowercase PostgreSQL tables. SQL initialization and incremental migrations remain schema authority; the runtime does not recreate existing databases. The retired target validation tooling remains absent.
- Procurement persists purchases and goods receipts with Dapper. First-time receipt commit stages a producer-owned `GoodsReceived` event in the same PostgreSQL transaction; receipt ID protects replay. Its relay sends that event to Kafka with normalized ProductId as partition key. Inventory Consumer handles it and applies an idempotent stock increase. A relay crash after publish may redeliver, so this is at-least-once delivery.

`samples/EfCoreWolverine/` is an isolated EF Core + Wolverine example that reuses
`InventoryItem` and the aggregate repository port. Its Application, Infrastructure,
and Host projects demonstrate an Eager transaction around a thin Kafka Handler and
Use Case. The scoped EF repository and outgoing publisher participate in Wolverine's
native inbox/outbox transaction; the repository does not commit. PostgreSQL `xmin`
provides concurrency control. This sample has its own schemas/topics and does not
replace Inventory's existing source-outbox completion owner. Inventory runtime now uses EF Core while preserving its capability-specific stock/reservation transactions; the sample separately demonstrates Wolverine's native inbox/outbox enrollment. See its README for setup and validation limits.

## Messaging And Integration

- WolverineFx is the messaging abstraction used by APIs and consumers.
- Kafka is the canonical broker and event-driven verification path. Inventory reservation events use normalized `ProductId` as their Kafka partition key so events for one product can preserve partition order; no cross-partition global ordering is promised.
- Kafka can deliver one topic to multiple independent consumer groups. A future broadcast requirement therefore triggers a topology comparison, not an automatic RabbitMQ migration.
- RabbitMQ packages and logical request/reply routing remain as a compatibility profile. The owner selected Kafka + RabbitMQ dual broadcast as the target direction, but current shared queue names still describe competing-consumer behavior and the code still selects one broker profile. Dual delivery is therefore not implemented: it requires exchange + per-consumer queues and one independent delivery state per broker destination before runtime proof.
- The producing bounded context owns integration-event meaning, schema, and compatibility. Consumers own only their reactions, projections, idempotency, retry, and dead-letter handling.
- Known logical channels include `orders.integration.events`, `products.integration.events`, `inventory.integration.events`, `inventory.requests`, and `orders.outbound.replies`.
- Orders reserves inventory through `ReserveInventoryRequestContract` / `ReserveInventoryResponseContract` request/reply over Wolverine, not through direct domain references.
- Procurement calls one of three configured supplier HTTP profiles (`direct`, `wiremock`, `microcks`). The fixed external supplier boundary is separate from Orders-to-Inventory MQ collaboration. An uncertain supplier submission is reconciled through its original identity; a new request ID is not a safe retry.
- `GoodsReceived` is a Procurement-owned event on `procurement.integration.events`; Inventory Consumer is its implemented subscriber. Receiving goods, not supplier acceptance, drives stock increase.

See `operations/context-map.md`, `operations/event-catalog.md`, and `operations/mq-topology.md` for operational detail and documented uncertainties.

## Runtime And Deployment

The repository defines seven product hosts:

- four ASP.NET Core Web APIs;
- three .NET Generic Host consumers.

`docker-compose/docker-compose.yml` defines the original three-context services, Kafka/Kafdrop, and observability. The procurement overlay adds Procurement and supplier sample hosts, two PostgreSQL databases (Procurement and sandbox), and Microcks; the frontend overlay adds two Vue 3/TypeScript apps served by Nginx. YARP provides `/web/`, `/admin/`, the four `/api/<context>` routes, and bounded supplier admin facades. Microcks's native UI stays at `http://127.0.0.1:8184/`. These overlays are a localhost lab without login or role authorization. See `operations/procurement-supplier-lab.md` and `operations/commerce-frontend.md` for exact Compose composition and operating steps.

## Tests And Validation Boundary

- `MQArchLab.slnx` contains 25 production projects, five sample projects and ten xUnit test projects. Six cover individual business contexts, three exercise supplier and EF Core/Wolverine samples, and CommerceFlow.Tests follows a single product through purchase, receipt, reservation and fulfillment.
- `InventoryControl.Tests` owns Inventory command/reservation tests. Its real PostgreSQL checks are explicitly opt-in and skipped during ordinary test runs.
- All projects under `src/` load the private `ArchPrecept.Analyzers.Core` package pinned in `src/Directory.Build.props` during ordinary builds. Repository conventions and per-project layer and role declarations let the analyzer select applicable rules. Orders treats direct state writes outside its event transition as build errors under `APDDD1009`. Run `dotnet build MQArchLab.slnx -c Release`. [ArchPrecept usage guide](guides/archprecept.md) · [Build settings](../src/Directory.Build.props) · [Repository rules](../src/archprecept.repository.xml) · [Orders domain configuration](../src/Order/DomainCore/SaleOrders.Domains/archprecept.project.xml)
- Each business context checks the direct references of its compiled Domain and Application assemblies against the four Infrastructure assemblies and persistence/transport libraries. Run `dotnet test MQArchLab.slnx -c Release --filter FullyQualifiedName~AssemblyBoundaryTests`. [Assembly boundary tests](../tests/Shared/AssemblyBoundaryTests.cs)
- `SaleOrders.Tests` includes an opt-in PostgreSQL case for appending a shipment and rejecting a stale writer. [Test setup](../tests/README.md)
- The target-owned analyzer and runtime-validation projects were retired by the owner-approved v0.9 AI-context upgrade and are absent from the repository and solution.
- v0.13 removed the former bundled mechanical-validation provider. The remaining `.ai/core/knowledge/dotnet/tooling/on-demand-mechanical-validation/` assets are reference-only recipes; they are not selected, activated, or wired into the target solution or build.

## Truth Ownership

- Current structure and versions: `MQArchLab.slnx`, `global.json`, `*.csproj`.
- Runtime topology: `docker-compose/`, host `Program.cs`, and appsettings files.
- Business behavior: `src/`, `tests/`, requirements, and validated specs.
- Project inventory: `.dev/project-config.yaml`, originally generated by the retired `repo-structure-sync` entry and now reconciled through `ai-context-init` refresh; its source scope and input digest are discovery provenance, not a validation gate.
- Reusable AI collaboration guidance: `.ai/core/knowledge/` and `.ai/core/skills/`; adopted target rules remain in `.dev/ai-context/TARGET-ENGINEERING-RULES.md`. Managed packages do not own product facts.
