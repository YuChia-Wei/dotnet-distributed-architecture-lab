# ArchPrecept 在商務系統中的使用方式

四個業務領域目前使用 NuGet.org 正式版 ArchPrecept `0.3.0`。分析器會對實作或繼承官方契約的型別預設套用對應規則，即使 XML 沒有選取相關 profile 也可能產生診斷。本專案沿用原有 XML 與診斷嚴重性。[0.3.0 版升級說明](https://github.com/YuChia-Wei/ArchPrecept/blob/v0.3.0/docs/releases/0.3.0.md)

先前從 0.1.0 升到 `0.2.0-preview.1` 的試驗找出 7 處聚合自行取時，後續修正改由應用層傳入業務時間。[安裝與比較結果](../workflows/2026-12-09-archprecept-preview/results.md) · [修正後的架構審查](../assessments/ASM-20261209-001/report.md)

AICF 0.25.1 提供開發與測試 skill 可選讀的 .NET 指引。實際參與編譯的分析器由 MSBuild 載入。[專案設定](../project-config.yaml) · [正式發行說明](https://github.com/YuChia-Wei/ai-collaboration-framework/releases/tag/v0.25.1)

## 從設定追到建置

| 檢查位置 | 在本專案的作用 |
| --- | --- |
| [src/Directory.Build.props](../../src/Directory.Build.props) | 在 `src/` 的 25 個專案以精確版本 `[0.3.0]` 和 `PrivateAssets="all"` 載入 `ArchPrecept.Analyzers.Core`。CS8032、CS9057、AD0001 與列出的 APDDD 診斷升為建置錯誤。 |
| [archprecept.repository.xml](../../src/archprecept.repository.xml) | 選取 core、DDD、framework、messaging、event-sourcing、adapters、delivery 與 web-api profiles。檔案明列 UseCase、Handler、RequestContractHandler 等名稱慣例。 |
| 各層的 `archprecept.project.xml` | 宣告 layer、角色及預期型別。例如 Orders 選取 event-sourced aggregate，Procurement 分別標明 purchase aggregate 與 value object。[Orders](../../src/Order/DomainCore/SaleOrders.Domains/archprecept.project.xml) · [Procurement](../../src/Procurement/DomainCore/Procurement.Domains/archprecept.project.xml) |
| [AICF installation](../../.ai/project/installation.json) 與 [target rules](../ai-context/TARGET-ENGINEERING-RULES.md) | installation 選取 skill、知識與 binding，target rules 說明適用範圍。維護時沿用上列 NuGet 和 XML 建置路徑。AICF 原生 analyzer、舊版 target validator 及範例模板均不在產品的分析器執行路徑。 |

## 各領域實際採用的契約

| 領域 | 聚合如何建立或還原 | 可觀察的行為 |
| --- | --- | --- |
| Products | `Product` 繼承 `AggregateRoot<Guid>`。建立商品 use case 使用正式建構子，Dapper 儲存商品。 | 商品具有可傳給倉管的 ID。新增商品與初始化庫存是兩次操作。[Product](../../src/Product/DomainCore/SaleProducts.Domains/Product.cs) |
| Inventory | `InventoryItem` 繼承 `AggregateRoot<Guid>`。初始化用 ProductId 和起始數量建立庫存，EF Core 負責重新查詢。 | 收貨依 ReceiptId 入帳，預留依 OperationId 記錄結果。庫存與待送訊息共用各自的本地交易。[庫存規格](../specs/domains/inventory-item/entity/inventory-item-spec.md) |
| Procurement | `PurchaseIdentity` 是 `IValueObject`，`PurchaseOrder` 實作 `IAggregateRoot<Guid>`。新單走 `Create`，持久化快照走 `Restore`。 | 從已保存的部分收貨狀態重建後，仍能辨識原收貨、拒絕超收並計算剩餘數量。[PurchaseOrder](../../src/Procurement/DomainCore/Procurement.Domains/PurchaseOrder.cs) |
| Orders | 建構子產生下單事件。`ArchPrecept.Contracts.Domain.EventSourcing` 提供歷史重播與版本確認。Dapper 依 stream 順序還原聚合，交易提交後才確認 pending events。 | 從事件重建商品、數量、金額、狀態與版本。同狀態再出貨一次，事件數保持原值。[Order](../../src/Order/DomainCore/SaleOrders.Domains/Order.cs) · [交易提交](../../src/Order/DomainCore/SaleOrders.Infrastructure/Applications/Repositories/OrderEventCommitter.cs) |

[目標工程規則](../ai-context/TARGET-ENGINEERING-RULES.md) 說明 Orders 的事件重播與版本確認契約，套件版本由 [Orders 領域專案](../../src/Order/DomainCore/SaleOrders.Domains/SaleOrders.Domains.csproj) 指定。

跨服務訊息採用 `ArchPrecept.Contracts.Messaging` 與 `ArchPrecept.Contracts.Application.Messaging`。各服務擁有訊息欄位與序列化格式；供應商 HTTP、Wolverine 路由及資料庫交易仍使用各自的 adapter。[事件目錄](../operations/event-catalog.md)

## 開發時如何驗證

在 repo 根目錄執行以下命令。第一個命令讓編譯器載入 ArchPrecept；第二個檢查四個領域的 Domain 與 Application 組件參考；第三個驗證從建立到重新載入的業務行為。測試專案採 plain xUnit v3。

```powershell
dotnet build MQArchLab.slnx -c Release
dotnet test MQArchLab.slnx -c Release --no-build --filter FullyQualifiedName~AssemblyBoundaryTests
dotnet test tests/CommerceFlow.Tests/CommerceFlow.Tests.csproj -c Release
```

需要檢查某個專案載入哪個分析器與 XML 時，可使用 `dotnet msbuild src/Order/DomainCore/SaleOrders.Domains/SaleOrders.Domains.csproj -getItem:PackageReference,AdditionalFiles` 檢視求值後的設定。

若要比較升級前後的分析範圍，請為各專案分別輸出編譯器 SARIF，再用對應版本套件內的 `tools/Get-ArchPreceptReport.ps1` 產生報告。0.3.0 的 JSON 報告使用 `schemaVersion=2`。`applicable` 表示規則適用，請另查 `execution` 欄位確認執行證據。`unknown` 表示缺少證據，不能據此判定通過。

資料庫鎖、交易失敗和實際 broker 投遞另有 PostgreSQL／Kafka 測試入口。[測試執行說明](../../tests/README.md)
