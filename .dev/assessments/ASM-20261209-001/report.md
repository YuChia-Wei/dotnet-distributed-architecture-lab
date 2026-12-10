# 四個商務領域的業務時間與架構審查

審查版本為 `e20cd0871321e3aabca9985ccfc044525f001d5a`，比較基準為 `e808b63`。評估範圍包含 Products、Orders、Inventory、Procurement 的寫入流程、直接呼叫端、資料還原、交易與測試。使用 AICF 0.24.1 的 `AGGREGATE-CLOCK-001` 指引，搭配 ArchPrecept `0.2.0-preview.1` 的既有 profiles。[AICF 時間指引](../../../.ai/core/knowledge/dotnet/architecture/ddd-cqrs/aggregate-standards.md) · [試驗基準](../../workflows/2026-12-09-archprecept-preview/results.md)

## 審查發現

**P2，既有庫存數量缺陷。** 增加庫存的 HTTP 入口接受未設範圍的 `int`，透過 use case 傳給 `InventoryItem.IncreaseStock`。庫存為 1 且增加 `int.MaxValue` 時，Release 的未檢查加法會產生 `int.MinValue`。儲存路徑核對原始庫存，資料表的 `Stock INT NOT NULL` 也允許負值，因而可能將負庫存與事件一併提交。已比對基準版本的相同加法。這項發現來自控制流程、Release 編譯選項與資料表定義的靜態核對。[HTTP 入口](../../../src/Inventory/Presentation/InventoryControl.WebApi/Controllers/InventoryController.cs) · [聚合](../../../src/Inventory/DomainCore/InventoryControl.Domains/InventoryItem.cs) · [提交路徑](../../../src/Inventory/DomainCore/InventoryControl.Infrastructure/Applications/Repositories/PostgresInventoryStockOutbox.cs) · [資料表](../../../docker-compose/sql-script/create_inventoryitems_table.sql)

**回歸防護。** 本分支沿用試驗版的診斷嚴重性。若日後在聚合加入新的 `DateTime.UtcNow`，一般 Release 建置會發出 `APDDD1029` 警告，仍可能成功結束。本次驗證另行讀取各專案的編譯器 SARIF 結果。[MSBuild 設定](../../../src/Directory.Build.props)

**既有 Orders 並行衝突。** `OrderEventCommitter` 在開啟交易前查詢 stream 版本。兩個寫入者同時通過檢查時，資料庫的 `UNIQUE(StreamId, Version)` 會擋下重複版本並回滾，所以事件與 outbox 仍保持一致。後抵達的寫入者可能收到 PostgreSQL 的唯一鍵例外；若較早在版本檢查階段失敗，則會收到 `DBConcurrencyException`。現有 PostgreSQL 案例涵蓋已過期的寫入者，兩種失敗路徑的例外語意仍有差異。[事件提交](../../../src/Order/DomainCore/SaleOrders.Infrastructure/Applications/Repositories/OrderEventCommitter.cs) · [唯一約束](../../../docker-compose/sql-script/create_orders_table.sql)

## 固定版本的檢查結果

| 路徑 | 核對結果 |
| --- | --- |
| Orders | 下單、取消、出貨與送達各取時一次，領域事件與同交易的對外事件共用 UTC 時間。輸入的 `OrderDate` 仍是業務日期。既有事件依原本的 JSON 及 stream 版本還原。[下單](../../../src/Order/DomainCore/SaleOrders.Applications/Commands/PlaceOrderCommand.cs) · [事件儲存測試](../../../tests/SaleOrders.Tests/OrderEventSourcingRepositoryTests.cs) |
| Products | 建立、更新與刪除都將時間值傳給聚合。使用正式 Dapper repository 與 SQLite 驗證更新後還原同一個 ID 和版本，還原時不建立新事件，軟刪除後版本繼續遞增。[持久化回歸](../../../tests/CommerceFlow.Tests/ProductPersistenceTests.cs) |
| Inventory | 建立庫存的 UUID v7 使用應用層提供的時間。庫存調整事件與相應的 outbox 訊息共用時間，重送收貨依 `ReceiptId` 取回既有結果。[聚合](../../../src/Inventory/DomainCore/InventoryControl.Domains/InventoryItem.cs) · [收貨儲存](../../../src/Inventory/DomainCore/InventoryControl.Infrastructure/Applications/Repositories/PostgresInventoryGoodsReceiptStore.cs) |
| Procurement | 建立採購單與收到供應商結果是兩個事實。後者在取回供應商回覆並鎖定目前採購單後，由應用層決定此次轉換時間。首筆收貨保留 UTC 毫秒精度，重播沿用原始 `ReceivedAt`。[採購用例](../../../src/Procurement/DomainCore/Procurement.Applications/ProcurementOperations.cs) · [固定時間與重播案例](../../../tests/Procurement.Tests/PurchaseScenarios.cs) |

Release 以同一組 XML 及嚴重性執行非增量建置，結果為 **0 錯誤、21 個其他警告**。40 個 solution 專案各有一份 Roslyn SARIF，其中 25 個產品專案共產生 440 筆 `APDDD0002` 設定資訊。未出現 ArchPrecept 違規診斷或分析器載入失敗。PostgreSQL 與 Kafka 啟用後，10 份 TRX 共 **235 通過、0 失敗、0 略過**。涵蓋庫存調整、採購冪等與收貨、訂單事件重播、Products 重建及跨服務流程。

本次調整包含 C# 聚合、use case 與提交埠的簽名。Solution 內的呼叫端均已重新編譯。HTTP、跨領域訊息與資料表沿用原契約。

## 架構評分

**綜合評分為 8.5／10**。五項各占 2 分，衡量這四個領域在本次審查路徑的實作。Codex 獨立審查為 9.0／10，Gemini 為 8.0／10。逐項核對後，綜合評分在交易面向納入 Gemini 指出的 Orders 並行例外差異。兩次審查均未確認這次修正引入可重現的阻擋缺陷。

| 面向 | 分數 | 判斷依據 |
| --- | ---: | --- |
| 領域時間 | 2.0 | 聚合接受時間值，區分訂單日期、事件發生時間及收貨重播時間。 |
| 應用與領域責任 | 1.5 | 時鐘與供應商 I/O 放在適當層級。庫存聚合仍有上述數量不變量缺口。 |
| 事件與重播相容性 | 2.0 | 保留事件格式、原始收貨事實，以及既有訂單重播與版本語意。 |
| 交易與並行 | 1.5 | 採購鎖內決策、庫存冪等及原子提交有服務測試。Orders 的兩條並行衝突路徑可能回傳不同例外。 |
| 回歸防護 | 1.5 | 有固定時間、還原與交易案例。試驗設定仍允許 APDDD1029 以警告通過建置。 |

## Gemini Neon 意見的核對

使用 `agy 1.5.27` 明確指定 `gemini-4-neon-high`，以標準輸入送入固定 Git 差異、AICF 指引與關聯原始碼。差異 SHA-256 為 `6b182dcd5141dea816cd33ebad5a1473db4a0f51a0fca604c6dc7970c15f3cb3`。Gemini 的完成回應核對了相同的 commit 和差異雜湊。它執行靜態審查；上述建置與服務測試由 Codex 另外執行。[Gemini 完整審查原文與分項評分](evidence/gemini-review.md)

- **採購交易重試。** 目前 PostgreSQL adapter 在鎖內呼叫一次 decision，再提交或回滾。Gemini 提醒，若未來 adapter 在同一次提交中重新執行 decision，可能取得不同時間。另外，submission port 的 `Action<PurchaseOrder>` 可表達比供應商狀態更廣的操作。目前兩個呼叫端只會套用供應商結果或標記未知。[採購提交埠與呼叫端](../../../src/Procurement/DomainCore/Procurement.Applications/ProcurementOperations.cs) · [PostgreSQL 實作](../../../src/Procurement/DomainCore/Procurement.Infrastructure/PostgresPurchaseStore.cs)
- **UTC 與技術時間。** 現行寫入路徑由 `GetUtcNow()` 或 `UtcDateTime` 供應時間。公開 C# 成員仍可直接接收其他偏移的時間值。Orders 持久化欄位 `Timestamp` 在寫入時取值，重播讀取事件資料；序列化事件與 outbox 的業務時間則來自同一次操作。訊息投遞 ID 與寫入時間具有各自的技術用途。
- **測試與註冊。** 供應商測試替身隨埠改為 callback，案例仍直接斷言 HTTP 結果錯誤時，輸出及儲存狀態皆為 `SubmissionUnknown`，而且沒有供應商訂單編號。範例 host 先註冊系統時鐘，再套用自訂 services；四個現行產品 context 的 composition root 均有預設時鐘。舊版整合事件的便利建構式仍可直接取時，已檢查的業務寫入路徑顯式傳遞發生時間。[供應商錯誤案例](../../../tests/Procurement.Tests/SupplierGatewayScenarios.cs) · [範例 host](../../../samples/EfCoreWolverine/EfCoreWolverine.Host/SampleHost.cs)
