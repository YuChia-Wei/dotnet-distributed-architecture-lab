# .NET 分散式訊息架構實驗室

[English](README.en.md)

英文翻譯文件為 `README.en.md`。

`dotnet-mq-arch-lab` 是以 .NET 10 建立的分散式商務範例專案，用來實作與驗證 DDD、Clean Architecture、CQRS、事件驅動整合、Outbox、Event Sourcing，以及以訊息佇列進行 bounded-context 協作的做法。

Repository 同時維護一套可重用的 AI collaboration context；產品真相以 `src/`、`tests/`、`docker-compose/` 與 `.dev/` 中經驗證的專案文件為準，可攜式 AI 規則則以 `.ai/core/knowledge/` 與本專案的 `.dev/ai-context/` 權威文件 為準。

## Bounded Contexts

| Context | Responsibility | Runtime hosts |
| --- | --- | --- |
| Products | 商品建立、查詢、更新與刪除 | `SaleProducts.WebApi`, `SaleProducts.Consumer` |
| Orders | 訂單建立與 shipped/delivered/cancelled lifecycle | `SaleOrders.WebApi`, `SaleOrders.Consumer` |
| Inventory | 商品庫存初始化、增加、扣減與補貨；EF Core 練習 context | `InventoryControl.WebApi`, `InventoryControl.Consumer` |
| Procurement | 供應商報價、採購、結果對帳與實際收貨；Dapper | `Procurement.WebApi` |

跨 context contracts 位於 `src/BC-Contracts/`。Orders 與 Inventory 的庫存預留流程透過 Wolverine request/reply 與 MQ channels 協作；integration events 透過各 context 擁有的 topic/queue 發布。
Procurement 透過固定 HTTP profile 呼叫外部供應商；收貨提交後才以 Kafka `GoodsReceived` 通知 Inventory 入庫。SupplierSandbox、SupplierMock 與 Microcks 是外部系統實驗工具，不是商務 bounded context。

[Consumer 並行範例](.dev/operations/consumer-parallel-examples.md) 說明 Task.WhenAll、同一外部事件觸發兩個獨立 handler，以及既有 Compose 的回歸與 E2E 指令。

Inventory 正式路徑使用 **EF Core**；Products、Orders 與 Procurement 使用 **Dapper**，可對照兩種資料存取實作。Inventory 的既有資料表、庫存預留防重與 source outbox 交易保持相容。學習入口見 [Inventory EF Core 指南](.dev/operations/inventory-efcore.md)。

四個商務 bounded context 採用 nuget.org 的 ArchPrecept `0.1.0`。Products 與 Inventory 使用套件的聚合與領域事件契約，Procurement 使用聚合身分與值物件介面，Orders 另採事件溯源，在 PostgreSQL 交易提交後才確認事件版本。跨服務訊息與發佈器共用套件契約。執行 `dotnet build MQArchLab.slnx -c Release` 會一併檢查產品程式的架構規則。[架構與分析器設定](.dev/ARCHITECTURE.md) · [資料庫測試](tests/README.md)

[EF Core + Wolverine 交易範例](samples/EfCoreWolverine/README.md) 示範 Aggregate Repository、Use Case、原生 inbox／outbox 與共同交易，附獨立 PostgreSQL／Kafka 環境及操作指令。

## 技術棧

- .NET SDK `10.0.302`（`global.json` 允許 `latestMajor` roll-forward）、主要 target framework `net10.0`
- ASP.NET Core Web API、Scalar OpenAPI UI
- WolverineFx `6.36.0`
- Kafka（canonical broker；目前 Docker Compose 啟用，並以 producer-selected partition key 驗證同一業務實體的順序消費）
- RabbitMQ（deferred compatibility profile；Compose service 預設註解，目前共享 queue 不是廣播拓撲，是否轉換或同步部署需另行評估）
- PostgreSQL `16.15-alpine`、EF Core `10.0.12`（Inventory）、Dapper `2.1.79`（Products／Orders／Procurement）、Npgsql／Npgsql EF provider `10.0.3`
- Vue 3、TypeScript、Nginx（選用的前台／管理後台 Compose overlay）；WireMock.Net 與 Microcks（供應商 API 實驗）
- xUnit v3 `4.0.0` (`xunit.v3.mtp-off` / VSTest)、Moq/NSubstitute、Shouldly
- OpenTelemetry Collector Contrib `0.159.0`、Prometheus `3.14.0`、Tempo `2.10.7`、Loki `3.7.7`、Grafana `13.2.1`

精確版本與證據路徑見 [.dev/project-config.yaml](.dev/project-config.yaml) 與 [.dev/requirement/TECH-STACK-REQUIREMENTS.MD](.dev/requirement/TECH-STACK-REQUIREMENTS.MD)。

## 專案結構

```text
src/
  BC-Contracts/       跨 bounded-context contracts
  BuildingBlocks/     共用的訊息傳輸設定與診斷範例
  Shared/             尚未填入 domain concepts 的 Shared Kernel placeholder
  Product/            Products bounded context
  Order/              Orders bounded context
  Inventory/          Inventory bounded context
  Procurement/        Procurement bounded context
  Frontend/           Web 與 Admin Vue 應用
tests/                 產品與 domain tests
samples/               可獨立執行的技術整合範例
docker-compose/        本機服務與 observability topology
sql-script/            PostgreSQL 初始化腳本
.dev/                  專案知識、requirements、specs、operations 與 workflows
.ai/                   Canonical reusable AI context
.agents/, .claude/     Runtime-specific skill wrappers
```

Solution 入口為 `MQArchLab.slnx`。四個商務 context 各有 Domain、Application、Infrastructure 與 Web API；Products、Orders、Inventory 另有 Consumer，Procurement 的收貨 outbox relay 位於其 Web API。兩個 Vue 應用不屬於 .NET solution projects。

## 啟動本機環境

必要條件：

- .NET 10 SDK
- Docker 與 Docker Compose

啟動完整環境：

```powershell
docker compose `
  -f ./docker-compose/docker-compose.yml `
  -f ./docker-compose/docker-compose.override.yml `
  up -d --build
```

上述基礎 Compose 會啟動原有三組 API/Consumer、無身分認證的 YARP Gateway、三個 PostgreSQL databases、Kafka/Kafdrop，以及 OpenTelemetry/Grafana observability stack。採購、供應商與兩套前端需套用各自的 Compose overlay；見下方實驗入口。

預設 host 入口：

- YARP Gateway（無身分認證）：`http://localhost:8888`（`/api/orders`、`/api/products`、`/api/inventory`）
- Grafana：`http://localhost:3001`

`docker-compose.override.yml` 只讓 YARP Gateway 與 Grafana 發布 host ports；APIs、Consumers、Kafka、Kafdrop、PostgreSQL、OpenTelemetry Collector、Tempo、Loki 與 Prometheus 僅透過 Compose 內部 network 通訊。基礎 `docker-compose.yml` 保持原始 standalone bindings，不受此部署 profile 影響。

PostgreSQL image 固定在 16 系列的最新 patch，讓既有 named volumes 可以直接繼續使用；跨 PostgreSQL major version 需要另外規劃資料升級，不應只替換 image tag。Tempo 固定在最新的 2.10 patch，因為 Tempo 3.0.3 在低流量 monolithic mode 仍會將正常的 idle scheduler 狀態持續記為 error，會污染本實驗室的例外診斷；設定已改為 scoped overrides，保留 OTLP、Jaeger 與 Zipkin receivers，並移除新版已不支援的 OpenCensus receiver。

### 查詢錯誤與例外

開啟 Grafana 的 [System Errors & Exceptions](http://localhost:3001/d/system-errors-exceptions/system-errors-exceptions) dashboard，即可依 service 與文字快速篩選 `Error`、`Critical`、`Fatal` logs，以及任何帶有 exception metadata 的 log。展開具有 `trace_id` 的 log 後，按下 `View trace` 會直接開啟對應的 Tempo trace；背景工作若沒有 active trace context，則只會顯示 log，不會建立無法對應的連結。

Orders 與 Inventory APIs 目前將 `wolverine_node_assignments` health-check traces 取樣為每 10 分鐘最多保留一次，避免預設約每 10 秒的背景檢查淹沒 Tempo，又保留少量診斷資料：

```csharp
options.Durability.NodeAssignmentHealthCheckTraceSamplingPeriod = TimeSpan.FromMinutes(10);
```

程式碼旁也保留以下「完全不輸出」範例，但以註解停用，因此目前不會套用：

```csharp
// options.Durability.NodeAssignmentHealthCheckTracingEnabled = false;
```

這兩個設定 API 自 WolverineFx `5.9.0` 起提供，適用於本專案的 `6.36.0`，並仍存在於 Wolverine `6.x`。若使用 `DurabilityMode.Solo`，Wolverine `5.39.5` 與 `6.19.0` 曾有取樣週期無法抑制 recurring trace 的已知問題；本 Compose 使用預設的 Balanced mode，不受該 Solo-mode 問題影響。

### 驗證 Wolverine Consumer 例外處理

Compose 會明確啟用僅供實驗使用的 exception-policy probe；直接以其他設定啟動 Product API 時，此功能預設關閉並回傳 HTTP 404。Probe 不會修改產品、庫存或訂單資料。

透過無身分認證的 YARP Gateway 觸發 timeout policy：

```powershell
$probe = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8888/api/products/diagnostics/consumer-exception-policy/timeout
$probe
```

或觸發未分類例外的 fallback policy：

```powershell
$probe = Invoke-RestMethod -Method Post `
  -Uri http://localhost:8888/api/products/diagnostics/consumer-exception-policy/unhandled
$probe
```

兩個端點都會回傳 HTTP 202，以及可用來追蹤整段處理流程的 `probeId`。不支援的 failure kind 會回傳 HTTP 400。

使用回傳的 `probeId` 查看 Orders Consumer 的 handler 執行紀錄：

```powershell
$handlerPattern = "Consumer exception policy probe $($probe.probeId) is throwing"
docker logs orders-consumer 2>&1 | Select-String -SimpleMatch $handlerPattern
```

預期 `timeout` 共執行 4 次（初次執行加 3 次 scheduled retries），`unhandled` 共執行 2 次（初次執行加 1 次 retry）。所有嘗試耗盡後，訊息會進入 Kafka native dead-letter topic `wolverine-dead-letter-queue`。

從 DLQ 找出這次 probe 的 exception type、`attempts` header 與 payload：

```powershell
docker exec kafka /opt/kafka/bin/kafka-console-consumer.sh `
  --bootstrap-server localhost:9092 `
  --topic wolverine-dead-letter-queue `
  --from-beginning `
  --timeout-ms 10000 `
  --property print.headers=true 2>&1 |
  Select-String $probe.probeId
```

`timeout` 的 terminal record 應包含 `System.TimeoutException` 與 `attempts:4`；`unhandled` 應包含 `System.InvalidOperationException` 與 `attempts:2`。Topic 會保留先前的實驗訊息，因此請以本次回傳的 `probeId` 篩選。

執行 solution tests：

```powershell
dotnet test MQArchLab.slnx
```

本 repository 目前沒有 active target-owned analyzer 或 runtime-validator projects。它們已在受治理的 v0.9 AI context 升級中退役，v0.13 framework 也已移除先前的 bundled mechanical-validation provider。現在僅保留 `.ai/core/knowledge/dotnet/tooling/on-demand-mechanical-validation/` 下的 reference-only recipes；它們未被選用、未加入 `MQArchLab.slnx`、未接入 build，也未啟用。

## 前台與管理後台

兩套 Vue 3 / TypeScript 應用位於 `src/Frontend/Web` 與 `src/Frontend/Admin`，以 Nginx 提供正式建置，經同一個 YARP 入口存取。

```powershell
./scripts/frontend-lab/Start-Lab.ps1
```

- [作業工作台](http://127.0.0.1:8888/web/)：內部業務／倉管的商品查詢、銷售訂單、庫存、採購與收貨。
- [管理後台](http://127.0.0.1:8888/admin/)：商品主檔、服務狀態、WireMock.Net／Microcks mock 與 proxy 控制、供應商沙盒。

腳本復用 `mqarchlab-pr5-integration`，保留既有資料 volumes，僅啟動指定服務。這是無登入與角色授權的 localhost 實驗環境。完整路由、操作與故障排查請見[前端實驗操作手冊](.dev/operations/commerce-frontend.md)。
四個業務 API 走 `/api/products`、`/api/orders`、`/api/inventory`、`/api/procurement`；管理外觀僅提供固定的 `/api/admin/supplier-mock/*` 與 `/api/admin/supplier-sandbox/*`。Microcks 原生 UI 另在 `http://127.0.0.1:8184/`。[外部 API 測試方案指南](.dev/guides/external-api-testing/README.md)比較 WireMock.Net 與 Microcks 的適用情境。

## 專案知識入口

- [.dev/ARCHITECTURE.md](.dev/ARCHITECTURE.md)：目前產品架構與依賴邊界
- [.dev/requirement/distributed-commerce-bounded-context-overview.md](.dev/requirement/distributed-commerce-bounded-context-overview.md)：bounded-context requirement baseline
- [.dev/specs/INDEX.MD](.dev/specs/INDEX.MD)：domain 與 test specs
- [商務操作流程與相依測試](.dev/specs/tests/cross-domain/commerce-operation-dependencies.test-spec.md) 涵蓋訂單履約、採購收貨，以及跨服務失敗時的可觀察結果。
- [ArchPrecept 0.1.0 使用現況](.dev/guides/archprecept.md) 列出各層採用的契約、分析器設定與檢查方式。
- [Procurement 正式規格](.dev/specs/domains/procurement/README.md)／[測試規格](.dev/specs/tests/procurement/README.md)：採購狀態、API、供應商與收貨整合契約
- [.dev/specs/current-system-extension.md](.dev/specs/current-system-extension.md)：現況相對於三 context 重建基線的擴充邊界
- [.dev/operations/context-map.md](.dev/operations/context-map.md)：context relationships
- [.dev/operations/event-catalog.md](.dev/operations/event-catalog.md)：events 與 request/reply contracts
- [.dev/operations/mq-topology.md](.dev/operations/mq-topology.md)：Kafka/RabbitMQ topology
- [.dev/operations/procurement-supplier-lab.md](.dev/operations/procurement-supplier-lab.md)：採購、供應商 mock/proxy 與實際收貨實驗操作

## AI 協作入口

- `AGENTS.md`：canonical agent collaboration guide
- `.ai/INDEX.MD`：AI package 與 knowledge 索引
- [.ai/project/installation.json](.ai/project/installation.json)：AICF 0.24.0 的套件選擇與知識綁定
- [.ai/framework.lock](.ai/framework.lock)：installer 產生的已安裝資源清冊
- `.dev/ai-context/TARGET-ENGINEERING-RULES.md`：保留的目標規則與客製化
- [.agents/skills/](.agents/skills/)、[.claude/skills/](.claude/skills/)：依安裝選擇使用實際 runtime 入口
- [0.19.0 本機試用結果](.dev/workflows/2026-10-04-framework-019-init/results.md)：ai-context-init 0.2.0 試用及後續交付紀錄；只證明所記載範圍，不代表目前執行、驗收或 main 整合已通過

AI context 更新後若專案真相與來源 framework 衝突，依目前 repository evidence 修正目標權威，不得沿用來源 repo 的產品名稱、credentials、ports、domains 或 workflow records。歷史紀錄中的 `repo-structure-sync` 名稱只代表當時紀錄。
