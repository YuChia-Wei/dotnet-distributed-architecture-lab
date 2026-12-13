# .NET Distributed Messaging Architecture Lab

[繁體中文](README.md)

This document is the English translation of the canonical Traditional Chinese repository `README.md`.

`dotnet-mq-arch-lab` is a distributed commerce sample project built with .NET 10. It implements and validates DDD, Clean Architecture, CQRS, event-driven integration, Outbox, Event Sourcing, and message-queue-based collaboration between bounded contexts.

Verify product behavior against `src/`, `tests/`, `docker-compose/` and validated documents in `.dev/`. [Framework knowledge](.ai/INDEX.MD) provides reusable guidance. The [project engineering rules](.dev/ai-context/TARGET-ENGINEERING-RULES.md) determine what applies here.

## Bounded Contexts

| Context | Responsibility | Runtime hosts |
| --- | --- | --- |
| Products | Create, query, update, and delete products | `SaleProducts.WebApi`, `SaleProducts.Consumer` |
| Orders | Create orders and manage the shipped/delivered/cancelled lifecycle | `SaleOrders.WebApi`, `SaleOrders.Consumer` |
| Inventory | Initialize, increase, decrease, and replenish product inventory | `InventoryControl.WebApi`, `InventoryControl.Consumer` |
| Procurement | Supplier quotes, purchases, reconciliation, and actual goods receipts | `Procurement.WebApi` |

Cross-context contracts are located under `src/BC-Contracts/`. The inventory reservation flow between Orders and Inventory collaborates through Wolverine request/reply and MQ channels; integration events are published through the topic/queue owned by each context.
Procurement calls an external supplier through fixed HTTP profiles. Only a committed goods receipt publishes Kafka `GoodsReceived` for Inventory to increase stock. SupplierSandbox, SupplierMock, and Microcks are external-system lab tools, not business bounded contexts.

See [Task.WhenAll / two external-event handlers](.dev/operations/consumer-parallel-examples.md) (Consumer parallel examples); includes the existing Compose regression and E2E commands.

Inventory uses **EF Core**, while Products, Orders, and Procurement use **Dapper** as contrasting persistence examples. Existing Inventory tables, reservation idempotency and source-outbox transactions remain compatible. See the [Inventory EF Core guide](.dev/operations/inventory-efcore.md).

The four business contexts use ArchPrecept `0.2.0` from nuget.org. Products and Inventory use its aggregate and domain-event contracts, Procurement uses its aggregate identity and value-object interfaces, and Orders uses event sourcing and confirms the stream version after the PostgreSQL commit. Cross-context messages and publishers use the messaging contracts. Run `dotnet build MQArchLab.slnx -c Release` to check the production architecture rules. [Architecture and analyzer configuration](.dev/ARCHITECTURE.md) · [Database tests](tests/README.md)

The [EF Core + Wolverine transaction sample](samples/EfCoreWolverine/README.md) demonstrates an aggregate repository, use case, native inbox/outbox, and shared transaction, with dedicated PostgreSQL/Kafka setup and run commands.

## Technology Stack

- .NET SDK `10.0.302` (`global.json` permits `latestMajor` roll-forward), with `net10.0` as the primary target framework
- ASP.NET Core Web API and Scalar OpenAPI UI
- WolverineFx `6.36.0`
- Kafka (the canonical broker; enabled in Docker Compose, with producer-selected partition keys used to verify per-business-entity ordering)
- RabbitMQ (a deferred compatibility profile; its Compose service is commented out, current shared queues are not broadcast topology, and migration or dual deployment requires a separate evaluation)
- PostgreSQL `16.15-alpine`, EF Core `10.0.12` (Inventory), Dapper `2.1.79` (Products/Orders/Procurement), and Npgsql / Npgsql EF provider `10.0.3`
- Vue 3, TypeScript, and Nginx in the optional frontend overlay; WireMock.Net and Microcks in the supplier API lab
- xUnit v3 `4.0.0` (`xunit.v3.mtp-off` / VSTest), Moq/NSubstitute by test project, and Shouldly
- OpenTelemetry Collector Contrib `0.159.0`, Prometheus `3.14.0`, Tempo `2.10.7`, Loki `3.7.7`, and Grafana `13.2.1`

For exact versions and evidence paths, see [.dev/project-config.yaml](.dev/project-config.yaml) and [.dev/requirement/TECH-STACK-REQUIREMENTS.MD](.dev/requirement/TECH-STACK-REQUIREMENTS.MD).

## Project Structure

```text
src/
  BC-Contracts/       Cross-bounded-context contracts
  BuildingBlocks/     Shared transport configuration and diagnostic messages
  Shared/             Shared Kernel placeholder with no domain concepts yet
  Product/            Products bounded context
  Order/              Orders bounded context
  Inventory/          Inventory bounded context
  Procurement/        Procurement bounded context
  Frontend/           Web and Admin Vue applications
tests/                 Product and domain tests
docker-compose/        Local services and observability topology
sql-script/            PostgreSQL initialization scripts
.dev/                  Project knowledge, requirements, specs, operations, and workflows
.ai/                   Canonical reusable AI context
.agents/, .claude/     Runtime-specific skill wrappers
```

The solution entry point is `MQArchLab.slnx`. All four business contexts have Domain, Application, Infrastructure, and Web API projects. Products, Orders, and Inventory also have Consumers; Procurement hosts its receipt outbox relay in its Web API. The two Vue applications are outside the .NET solution.

## Start the Local Environment

Prerequisites:

- .NET 10 SDK
- Docker and Docker Compose

Start the complete environment:

```powershell
docker compose `
  -f ./docker-compose/docker-compose.yml `
  -f ./docker-compose/docker-compose.override.yml `
  up -d --build
```

The base Compose topology starts the original three API/Consumer pairs, an authentication-free YARP Gateway, three PostgreSQL databases, Kafka/Kafdrop, and the OpenTelemetry/Grafana observability stack. Procurement, supplier tools, and the frontends use separate Compose overlays.

Default host entry points:

- YARP Gateway (authentication-free): `http://localhost:8888` (`/api/orders`, `/api/products`, and `/api/inventory`)
- Grafana: `http://localhost:3001`

`docker-compose.override.yml` publishes host ports only for the YARP Gateway and Grafana. APIs, Consumers, Kafka, Kafdrop, PostgreSQL, the OpenTelemetry Collector, Tempo, Loki, and Prometheus communicate only through the internal Compose network. The base `docker-compose.yml` retains its original standalone bindings and is not changed by this deployment profile.

The PostgreSQL image is pinned to the latest patch in the 16 series so existing named volumes remain directly usable. Moving across PostgreSQL major versions requires a separate data-upgrade plan and must not be performed by changing only the image tag. Tempo is pinned to the latest 2.10 patch because Tempo 3.0.3 still records a normal idle-scheduler state as recurring errors in low-volume monolithic mode, which would pollute this lab's exception diagnostics. The configuration now uses scoped overrides, retains the OTLP, Jaeger, and Zipkin receivers, and removes the OpenCensus receiver no longer supported by newer releases.

### Query Errors and Exceptions

Open the Grafana [System Errors & Exceptions](http://localhost:3001/d/system-errors-exceptions/system-errors-exceptions) dashboard to quickly filter `Error`, `Critical`, and `Fatal` logs, plus any log carrying exception metadata, by service and text. Expand a log that has a `trace_id`, then select `View trace` to open the corresponding Tempo trace. A background operation without an active trace context has only a log entry and therefore no trace link.

The Orders and Inventory APIs currently sample `wolverine_node_assignments` health-check traces to at most one trace every 10 minutes. This retains a small amount of diagnostic data without allowing the roughly 10-second background check to overwhelm Tempo:

```csharp
options.Durability.NodeAssignmentHealthCheckTraceSamplingPeriod = TimeSpan.FromMinutes(10);
```

The adjacent source comment also retains this fully disabled example, but it is commented out and therefore not applied:

```csharp
// options.Durability.NodeAssignmentHealthCheckTracingEnabled = false;
```

Both settings have been available since WolverineFx `5.9.0`, work with this project's `6.36.0`, and remain available in Wolverine `6.x`. With `DurabilityMode.Solo`, Wolverine `5.39.5` and `6.19.0` had a known issue where the sampling period did not suppress the recurring trace. This Compose topology uses the default Balanced mode and is not affected by that Solo-mode issue.

### Verify Wolverine Consumer Exception Handling

Compose explicitly enables a lab-only exception-policy probe. When the Product API is started with other configuration, this capability is disabled by default and returns HTTP 404. A probe does not modify product, inventory, or order data.

Trigger the timeout policy through the authentication-free YARP Gateway:

```powershell
$probe = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8888/api/products/diagnostics/consumer-exception-policy/timeout
$probe
```

Or trigger the fallback policy for an unclassified exception:

```powershell
$probe = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8888/api/products/diagnostics/consumer-exception-policy/unhandled
$probe
```

Both endpoints return HTTP 202 and a `probeId` that correlates the complete processing path. An unsupported failure kind returns HTTP 400.

Use the returned `probeId` to inspect Orders Consumer handler executions:

```powershell
$handlerPattern = "Consumer exception policy probe $($probe.probeId) is throwing"
docker logs orders-consumer 2>&1 | Select-String -SimpleMatch $handlerPattern
```

Expect `timeout` to execute 4 times in total (the initial attempt plus 3 scheduled retries), and `unhandled` to execute 2 times (the initial attempt plus 1 retry). After all attempts are exhausted, the message reaches the Kafka native dead-letter topic `wolverine-dead-letter-queue`.

Find the exception type, `attempts` header, and payload for this probe in the DLQ:

```powershell
docker exec kafka /opt/kafka/bin/kafka-console-consumer.sh `
  --bootstrap-server localhost:9092 `
  --topic wolverine-dead-letter-queue `
  --from-beginning `
  --timeout-ms 10000 `
  --property print.headers=true 2>&1 |
  Select-String $probe.probeId
```

The terminal record for `timeout` should contain `System.TimeoutException` and `attempts:4`; `unhandled` should contain `System.InvalidOperationException` and `attempts:2`. The topic retains earlier lab messages, so filter with the `probeId` returned by the current request.

Run the solution tests:

```powershell
dotnet test MQArchLab.slnx
```

[ArchPrecept](.dev/guides/archprecept.md) runs architecture diagnostics under `src/` through MSBuild. The lab’s analyzer and runtime validator projects retired in v0.9 remain inactive. The framework removed its bundled validation provider in v0.13. The [mechanical validation examples](.ai/core/knowledge/dotnet/tooling/on-demand-mechanical-validation/README.md) remain unselected and inactive, outside `MQArchLab.slnx` and the build.

## Operations and administration frontends

The Vue 3 / TypeScript applications in `src/Frontend/Web` and `src/Frontend/Admin` serve production builds with Nginx behind the same YARP gateway.

```powershell
./scripts/frontend-lab/Start-Lab.ps1
```

- [Operations workspace](http://127.0.0.1:8888/web/): product lookup, sales orders, inventory, procurement and receiving for internal sales and warehouse staff.
- [Administration](http://127.0.0.1:8888/admin/): product master data, service status, WireMock.Net/Microcks mock and proxy controls, and the supplier sandbox.

The helper reuses `mqarchlab-pr5-integration`, preserves existing data volumes and starts only selected services. This localhost lab has no login or role authorization. See the [frontend operations guide](.dev/operations/commerce-frontend.md) for routing, controls and troubleshooting (Traditional Chinese).
The four business APIs use `/api/products`, `/api/orders`, `/api/inventory`, and `/api/procurement`. Bounded admin facades use `/api/admin/supplier-mock/*` and `/api/admin/supplier-sandbox/*`; the native Microcks UI remains at `http://127.0.0.1:8184/`. The [external API testing guide](.dev/guides/external-api-testing/README.md) compares WireMock.Net and Microcks.

## Project Knowledge Entry Points

- [.dev/ARCHITECTURE.md](.dev/ARCHITECTURE.md): current product architecture and dependency boundaries
- [.dev/requirement/distributed-commerce-bounded-context-overview.md](.dev/requirement/distributed-commerce-bounded-context-overview.md): bounded-context requirement baseline
- [.dev/specs/INDEX.MD](.dev/specs/INDEX.MD): domain and test specs
- [Commerce operation dependency tests](.dev/specs/tests/cross-domain/commerce-operation-dependencies.test-spec.md) cover order fulfillment, purchase receipts and observable failures across services.
- [ArchPrecept usage](.dev/guides/archprecept.md) describes the contracts in each layer, analyzer configuration and verification commands.
- [Procurement specifications](.dev/specs/domains/procurement/README.md) / [test specifications](.dev/specs/tests/procurement/README.md): purchase state, API, supplier and receipt integration contracts
- [.dev/specs/current-system-extension.md](.dev/specs/current-system-extension.md): current additions beyond the earlier three-context reconstruction baseline
- [.dev/operations/context-map.md](.dev/operations/context-map.md): context relationships
- [.dev/operations/event-catalog.md](.dev/operations/event-catalog.md): events and request/reply contracts
- [.dev/operations/mq-topology.md](.dev/operations/mq-topology.md): Kafka/RabbitMQ topology
- [.dev/operations/procurement-supplier-lab.md](.dev/operations/procurement-supplier-lab.md): procurement, supplier mock/proxy, and goods receipt lab guide (Traditional Chinese)

## AI Collaboration Entry Points

- [AGENTS.md](AGENTS.md): canonical agent collaboration guide
- [.ai/INDEX.MD](.ai/INDEX.MD): AI package and knowledge index
- [.ai/project/installation.json](.ai/project/installation.json): AICF 0.25.1 package selection and knowledge bindings
- [.ai/framework.lock](.ai/framework.lock): installer-generated inventory of installed resources
- [.dev/ai-context/TARGET-ENGINEERING-RULES.md](.dev/ai-context/TARGET-ENGINEERING-RULES.md): retained target rules and customizations
- [.agents/skills/](.agents/skills/) and [.claude/skills/](.claude/skills/): actual runtime entries to use according to the saved installation selection
- [0.19.0 local trial results](.dev/workflows/2026-10-04-framework-019-init/results.md): ai-context-init 0.2.0 trial and later delivery records; evidence covers only the recorded scope and does not establish current execution, acceptance or main integration

When an AI context update conflicts with project truth, repair target authority from current repository evidence. Do not reuse the source repository's product names, credentials, ports, domains, or workflow records. The historical `repo-structure-sync` name describes only its original record.
