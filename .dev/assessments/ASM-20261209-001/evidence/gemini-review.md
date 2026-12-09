# Gemini 4 Neon (High) 原始審查意見

執行工具為 agy 1.5.27，模型參數為 `gemini-4-neon-high`。以下保留模型對固定差異的最終答覆。逐項核對結果與整體評分見[審查報告](../report.md)。

### 審查摘要與目標資訊

- **Reviewed Commit (Subject)**：`e20cd0871321e3aabca9985ccfc044525f001d5a`
- **Base Commit**：`e808b6340564eea1015b96074b22430af60e91a7`
- **Diff SHA256**：`6b182dcd5141dea816cd33ebad5a1473db4a0f51a0fca604c6dc7970c15f3cb3`
- **審查範圍與限制**：本次為純離線靜態程式碼審查，僅依據提供的完整 diff 與摘錄原始碼進行分析，**未執行任何建置或測試**。

整體而言，此 commit 依循 `AGGREGATE-CLOCK-001` 原則，系統性地清除了 `InventoryItem`、`Order`、`Product` 聚合根、`Inventory` 領域事件與 `PostgresPurchaseStore` 基礎設施中的隱式時鐘讀取，並將時間觀測上移至各 Bounded Context 的 Application Use Case（注入 `TimeProvider`）。以下列出具體審查路徑、可行動問題（區分新增與既有）、回歸／相容性風險，以及架構評分。

---

### 具體審查路徑（4 條端到端路徑）

1. **Inventory 庫存異動與收貨入庫路徑**
   - `src/Inventory/DomainCore/InventoryControl.Applications/Receipts/InventoryGoodsReceipt.cs`（`ApplyGoodsReceiptUseCase.ExecuteAsync`）→ `src/Inventory/DomainCore/InventoryControl.Infrastructure/Applications/Repositories/PostgresInventoryGoodsReceiptStore.cs`（`ApplyAndStageAsync`）→ `src/Inventory/DomainCore/InventoryControl.Domains/InventoryItem.cs`（`IncreaseStock`）→ `StockIncreased` 與 `ProductStockIncreasedIntegrationEvent`。
   - 同步檢視 `DecreaseStockUseCase`、`IncreaseStockUseCase`、`RestockUseCase`、`InitProductStockUseCase` 及 `ReserveInventoryUseCase`：`ApplyGoodsReceiptUseCase` 與三支庫存調整 Use Case 均只讀取一次 `clock.GetUtcNow()`，並將同一 `occurredOn` 傳給聚合與 Outbox 整合事件；`InventoryItem` 建構子改用 `Guid.CreateVersion7(occurredOn)`，移除隱藏的系統時鐘讀取。

2. **Order 事件溯源下單與生命週期轉換路徑**
   - `src/Order/DomainCore/SaleOrders.Applications/Commands/PlaceOrderCommand.cs`（`PlaceOrderUseCase.ExecuteAsync`）與 `CancelOrder.cs` / `ShipOrder.cs` / `DeliverOrder.cs` → `src/Order/DomainCore/SaleOrders.Domains/Order.cs`（建構子與 `Cancel` / `Ship` / `Deliver`）→ `src/Order/DomainCore/SaleOrders.Infrastructure/Applications/Repositories/OrderEventCommitter.cs`（`CommitAsync`）。
   - `Order` 完整區分呼叫端傳入的業務日期 `orderDate` 與操作發生時間 `occurredOn`，領域事件與整合事件（`OrderPlaced` / `OrderCancelled` / `OrderShipped` / `OrderDelivered`）攜帶相同 UTC 時間；但 `OrderEventCommitter.CommitAsync` 仍存在事件表 `Timestamp` 使用 `DateTime.UtcNow` 與交易外版本檢查等問題。

3. **Procurement 採購建立、對帳與收貨冪等路徑**
   - `src/Procurement/DomainCore/Procurement.Applications/ProcurementOperations.cs`（`CreatePurchaseUseCase.ExecuteAsync`、`ReconcilePurchaseUseCase.ExecuteAsync`、`ReceiveGoodsUseCase.ExecuteAsync`）→ `src/Procurement/DomainCore/Procurement.Infrastructure/PostgresPurchaseStore.cs`（`CommitAsync`）→ `src/Procurement/DomainCore/Procurement.Domains/PurchaseOrder.cs`（`Create`、`ApplySupplierOutcome`、`MarkUnknown`、`Receive`）。
   - 透過將 `IPurchaseSubmissionCommitter` 重構為 `CommitAsync(id, decide, ct)`，成功把 `DateTimeOffset.UtcNow` 與狀態轉換決策移出 `PostgresPurchaseStore`；`ReceiveGoodsUseCase` 於重複收貨時保留 `prior.ReceivedAt` 並維持毫秒 UTC 精度，但 `decide` 內讀取時鐘與介面過寬帶來新的交易重試／測試防護風險。

4. **Product 生命週期與 Sample Host 路徑**
   - `src/Product/DomainCore/SaleProducts.Applications/UseCases/{Create,Update,Delete}ProductUseCase.cs` → `src/Product/DomainCore/SaleProducts.Domains/Product.cs`（建構子、`Update`、`Delete`）；以及 `samples/EfCoreWolverine/EfCoreWolverine.Application/DecreaseStockUseCase.cs` 與 `samples/EfCoreWolverine/EfCoreWolverine.Host/{Program,SampleHost}.cs`。
   - `Product` 的建立、更新、軟刪除皆正確傳遞 `occurredOn` 並轉為 `occurredOn.UtcDateTime` 與 `Guid.CreateVersion7(occurredOn)`；`CommerceSqliteConnection` 亦將 Dapper 型別處理器上移至靜態建構子以支援獨立的 `ProductPersistenceTests`。

---

### 具體審查發現（Actionable Findings）

#### 1. [New][Medium] `CommitAsync` 委派內呼叫 `clock.GetUtcNow()` 具交易重試非冪等風險，且 `IPurchaseSubmissionCommitter` 邊界過寬
- **位置**：
  - `src/Procurement/DomainCore/Procurement.Applications/ProcurementOperations.cs`：`IPurchaseSubmissionCommitter.CommitAsync`、`CreatePurchaseUseCase.ExecuteAsync` / `MarkUnknown`、`ReconcilePurchaseUseCase.ExecuteAsync` / `MarkUnknown`、`ReceiveGoodsUseCase.ExecuteAsync`
  - `src/Procurement/DomainCore/Procurement.Infrastructure/PostgresPurchaseStore.cs`：`CommitAsync`
- **證據**：
  - `CreatePurchaseUseCase`、`ReconcilePurchaseUseCase` 與 `ReceiveGoodsUseCase` 皆在傳入 `CommitAsync` 的 `decide` lambda 內部呼叫 `clock.GetUtcNow()`。
  - `IPurchaseSubmissionCommitter` 由原本具語意限制的 `ApplyOutcomeAsync` / `MarkUnknownAsync` 改為開放任意 `Action<PurchaseOrder> decide`。
- **影響**：
  1. 雖然在鎖定後取時可避免 `UpdatedAt` 落後於並發寫入，但 `IPurchaseSubmissionCommitter` / `IGoodsReceiptCommitter` 契約並未保證 `decide` 僅執行一次；未來若基礎設施層加入 PostgreSQL 序列化衝突或死鎖重試，每次重試都會重新取時，破壞單次操作的時間一致性。
  2. `Action<PurchaseOrder>` 暴露完整聚合可變 API，呼叫端理論上可能誤於提交交易內呼叫 `Receive(...)`（該路徑不會處理收貨 outbox）。
- **建議**：
  - 在 `IPurchaseSubmissionCommitter` 保留具語意的方法簽章並由 Application 傳入時間參數（例如 `ApplyOutcomeAsync(Guid id, SupplierOrderOutcome outcome, DateTimeOffset occurredOn, CancellationToken ct)` 與 `MarkUnknownAsync(Guid id, DateTimeOffset occurredOn, CancellationToken ct)`），或在契約文件與實作中明確限制 `decide` 不得重試且由外層決定時間策略。

#### 2. [New][Medium] `UnknownStore` 測試替身失去「禁止套用無效供應商結果」的快速失敗防護
- **位置**：`tests/Procurement.Tests/SupplierGatewayScenarios.cs`：`UnknownStore.CommitAsync`
- **證據**：原實作中 `ApplyOutcomeAsync` 直接拋出 `InvalidOperationException("Invalid responses must not be applied.")`；改為 `CommitAsync(Guid id, Action<PurchaseOrder> decide, ...)` 後直接執行 `decide(Current!)`，移除了區分 `ApplyOutcome` 與 `MarkUnknown` 的防禦性斷言。
- **影響**：若未來程式碼誤將無效供應商回應導向 `ApplySupplierOutcome`，測試替身不會立即以專屬錯誤失敗，降低測試定位力。
- **建議**：若保留 `CommitAsync` 簽章，可在 `UnknownStore.CommitAsync` 執行 `decide` 後驗證 `Current!.State == PurchaseOrderState.SubmissionUnknown` 且 `Current.SupplierOrderId is null`；若依發現 #1 改回語意方法即可自然恢復該防護。

#### 3. [Pre-existing][Medium] `OrderEventCommitter.CommitAsync` 仍於基礎設施層使用 `DateTime.UtcNow` 與無參數 `Guid.CreateVersion7()`，且樂觀鎖檢查在交易外執行
- **位置**：`src/Order/DomainCore/SaleOrders.Infrastructure/Applications/Repositories/OrderEventCommitter.cs`：`CommitAsync`
- **證據**：
  - 寫入 `OrderEvents` 時於 `foreach` 迴圈內逐筆指定 `Timestamp = DateTime.UtcNow`；寫入 `OrderIntegrationOutbox` 時指定 `Id = Guid.CreateVersion7()`。
  - `SELECT MAX(Version) FROM OrderEvents WHERE StreamId = @StreamId` 在 `connection.BeginTransaction()` 之前執行，且 `catch` 區塊未處理並發寫入觸發的唯一鍵衝突轉譯。
- **影響**：
  - 即使 `OrderEvents.Timestamp` 定位為技術稽核欄位（不違反 `AGGREGATE-CLOCK-001` 領域規則），同一批次多筆事件仍會產生不一致的系統牆鐘時間，且與 `Data->>'OccurredOn'` 及 `OrderIntegrationOutbox.OccurredOn` 脫鉤，難以在測試或稽核排查中對齊。
  - 交易外查詢 `MAX(Version)` 存在 TOCTOU 競態視窗，高併發下會直接洩漏底層資料庫唯一鍵例外而非 `DBConcurrencyException`。
- **建議**：將 `OrderEvents.Timestamp` 明確對齊 `@event.OccurredOn`（或若需區分寫入時間，至少注入 `TimeProvider` 並於單次 commit 取得單一時間），Outbox ID 改用 `Guid.CreateVersion7(integrationEvent.OccurredOn)`；並將版本檢查納入交易內及處理唯一鍵違例轉譯為 `DBConcurrencyException`。

#### 4. [Pre-existing][Medium] `PurchaseOrder` 未強制將傳入的 `DateTimeOffset` 正規化為 UTC
- **位置**：`src/Procurement/DomainCore/Procurement.Domains/PurchaseOrder.cs`：`Create`、`ApplySupplierOutcome`、`MarkUnknown`、`Receive`
- **證據**：`purchase-order-spec.md` 明定 `CreatedAt / UpdatedAt | DateTimeOffset; application supplies UTC; receipts use millisecond UTC precision`，但 `PurchaseOrder` 直接儲存 `now` 參數，未執行 `now.ToUniversalTime()`（相較之下，`InventoryItem`、`Order`、`Product` 均顯式轉為 `occurredOn.UtcDateTime`）。且 `PurchaseScenarios.cs` 僅使用 `TimeSpan.Zero` 測試，未覆蓋非零時區偏移輸入。
- **影響**：若任何呼叫端傳入非 UTC 偏移（如 `+08:00`）的 `DateTimeOffset`，記憶體中聚合與 `GoodsReceipt.ReceivedAt` 會保留本地偏移，與規格及持久化回讀的 UTC 行為不一致。
- **建議**：在 `PurchaseOrder` 的 `Create`、`ApplySupplierOutcome`、`MarkUnknown`、`Receive` 內統一使用 `now.ToUniversalTime()`（或在 `Receive` 一併驗證／正規化毫秒 UTC 精度），並於 `PurchaseScenarios` 補上 `+08:00` 偏移測試。

#### 5. [New][Medium] 缺少靜態分析回歸防線，且部分修改路徑缺少時間傳遞／重播測試覆蓋
- **位置**：
  - `src/Directory.Build.props`（無新增 `AGGREGATE-CLOCK-001` 對應規則，且不涵蓋 `samples/`）
  - `tests/InventoryControl.Tests/PostgresInventoryGoodsReceiptStoreTests.cs`
  - `tests/SaleOrders.Tests/`（未見 `ShipOrderUseCase`、`DeliverOrderUseCase` 的時鐘傳遞測試與 `Order` 歷史事件重播保留時間戳測試）
  - `tests/Procurement.Tests/PurchaseScenarios.cs`（未驗證 `ReconcilePurchaseUseCase` 與 `MarkUnknown` 路徑的 `UpdatedAt`）
- **證據**：
  - `PostgresInventoryGoodsReceiptStoreTests.cs` 在 `ApplyAndStageAsync` 測試中未驗證 `IDomainEventDispatcher` 收到的 `StockIncreased.OccurredOn` 等於傳入的 `occurredOn.UtcDateTime`。
  - `order-spec.md` 新增「Historical events retain their stored timestamps on replay」，但 diff 中未加入對應斷言驗證重播後歷史事件時間不變。
  - `src/Directory.Build.props` 未新增禁止領域層使用 `DateTime.UtcNow` / `DateTimeOffset.UtcNow` / 無參數 `Guid.CreateVersion7()` 的 analyzer error 或架構測試。
- **建議**：補齊上述四類測試（特別是 `ShipOrderUseCase` / `DeliverOrderUseCase`、`PostgresInventoryGoodsReceiptStore` 的 domain event 時間斷言、`ReconcilePurchaseUseCase` / `MarkUnknown` 的 `UpdatedAt`、以及 `Order` 歷史重播時間驗證），並在 `Directory.Build.props` 或架構測試中加入 `AGGREGATE-CLOCK-001` 自動防回歸檢查。

#### 6. [Pre-existing][Low] 整合事件建構子仍允許省略 `occurredOn`，且部分 Application 層仍以無參數 `Guid.CreateVersion7()` 建立訊息 ID
- **位置**：
  - `src/Inventory/DomainCore/InventoryControl.Applications/Commands/{DecreaseStockCommand,IncreaseStockCommand,RetockCommand}.cs`
  - `tests/InventoryControl.Tests/PostgresInventoryReservationRepositoryTests.cs`（未修改 `WhenStagingInvalidReservation` 仍可編譯，顯示整合事件建構子仍具可選時間參數）
- **證據**：三支庫存命令仍以 `new IntegrationMessageDelivery(Guid.CreateVersion7(), ...)` 產生 `MessageId`，未傳入該次操作的 `occurredOn`；整合事件契約也未移除預設時鐘參數。
- **建議**：將 `Guid.CreateVersion7()` 改為 `Guid.CreateVersion7(occurredOn)` 以統一操作時間來源；若跨服務相容性允許，應將整合事件建構子的 `occurredOn` 設為必填或加上 `[Obsolete]` 警告以防止新呼叫點靜默退回系統時鐘。

#### 7. [New][Low] 領域事件建構子未驗證 `DateTimeKind.Utc`，且 `SampleHost` DI 註冊與主專案不一致
- **位置**：
  - `src/Inventory/DomainCore/InventoryControl.Domains/DomainEvents/{StockDecreased,StockIncreased,StockReturned}.cs`
  - `samples/EfCoreWolverine/EfCoreWolverine.Host/SampleHost.cs`（`BuildConsumer`）
- **證據**：
  - 三個庫存領域事件直接接收 `DateTime occurredOn` 並賦值，未檢查 `occurredOn.Kind == DateTimeKind.Utc`。
  - 主專案均使用 `services.TryAddSingleton(TimeProvider.System)`，但 `SampleHost.BuildConsumer` 使用 `services.AddSingleton(TimeProvider.System)`。
- **建議**：在領域事件建構子驗證 `DateTimeKind.Utc`（或直接接受 `DateTimeOffset` 並於內部取 `.UtcDateTime`）；`SampleHost.cs` 統一改為 `TryAddSingleton(TimeProvider.System)`。

---

### 回歸與相容性風險

1. **公開 API 與二進位破壞性變更（High 風險，若專案具外部呼叫端）**：
   - 多個 `public` 聚合建構子／方法（`InventoryItem`、`Order`、`Product`）、領域事件（`StockDecreased`、`StockIncreased`、`StockReturned`）、Application Port（`IInventoryGoodsReceiptStore.ApplyAndStageAsync`、`IPurchaseSubmissionCommitter`）與所有寫入 Use Case 建構子均變更簽章。本儲存庫內測試與宿主皆已同步更新，但若有外部模組或未納入此 diff 的宿主專案直接 new Use Case 或實作上述 Port，將發生編譯失敗。
2. **DI 宿主未註冊 `TimeProvider` 的執行期失敗風險（Medium 風險）**：
   - `Inventory`、`Order`、`Product` 已在各自的 `AddApplicationServices()` 中以 `TryAddSingleton(TimeProvider.System)` 保底；但 `Procurement` 僅在 `Procurement.WebApi/Program.cs` 註冊 `TimeProvider.System`，若有其他執行宿主或整合測試容器未經 `Program.cs` 而直接註冊 Procurement Use Case，將在解析相依時拋出 `InvalidOperationException`。
3. **`Guid.CreateVersion7(occurredOn)` 邊界值風險（Low 風險）**：
   - `InventoryItem`、`Order`、`Product` 建構子改用 `Guid.CreateVersion7(occurredOn)`；若呼叫端或測試誤傳 `default(DateTimeOffset)`（早於 1970-01-01 UTC），執行期將拋出 `ArgumentOutOfRangeException`。這本身有助於提早暴露未初始化時間值，但與先前無參數版本行為不同。
4. **反序列化相容性（Low 風險）**：
   - `StockDecreased`、`StockIncreased`、`StockReturned` 移除 `= DateTime.UtcNow` 並將 `occurredOn` 改為建構子必填參數；若存在缺少 `OccurredOn` 欄位的舊版 JSON 負載，`System.Text.Json` 反序列化會得到 `default(DateTime)` 而非先前誤產生的 `DateTime.UtcNow`（對重播語意反而更安全，但呼叫端需知悉行為差異）。

---

### 架構評分（滿分 10 分）

| 評分項目 | 得分 | 扣分說明 |
| --- | :---: | --- |
| **1. 領域時間所有權（Domain Time Ownership）** | **1.7 / 2.0** | 主要聚合（`InventoryItem`、`Order`、`Product`）與庫存領域事件皆成功移除隱式時鐘與無參數 `Guid.CreateVersion7()`。扣 **0.3 分**：`PurchaseOrder` 未將傳入 `DateTimeOffset` 正規化為 UTC（與規格及其他聚合不一致）；`Stock*` 領域事件直接接收 `DateTime` 未強制 `DateTimeKind.Utc`。 |
| **2. 應用程式邊界（Application Boundaries）** | **1.7 / 2.0** | 各 Use Case 統一注入 `TimeProvider` 並透過 `TryAddSingleton` 提供預設值，且成功將時鐘與決策移出 `PostgresPurchaseStore`。扣 **0.3 分**：`IPurchaseSubmissionCommitter.CommitAsync(id, Action<PurchaseOrder>, ct)` 暴露過寬的可變聚合邊界；整合事件仍保留可省略 `occurredOn` 的呼叫方式；部分庫存命令仍以無參數 `Guid.CreateVersion7()` 產生 `MessageId`，`SampleHost` 使用 `AddSingleton`。 |
| **3. 事件與重播相容性（Event / Replay Compatibility）** | **1.7 / 2.0** | 領域事件與整合事件共享單次 `occurredOn.UtcDateTime`，重複收貨重播保留 `prior.ReceivedAt` 與毫秒 UTC 精度，狀態不變時正確 no-op。扣 **0.3 分**：`OrderEventCommitter` 的 `OrderEvents.Timestamp` 仍於迴圈中以 `DateTime.UtcNow` 寫入（與 `Data.OccurredOn` 及 Outbox 時間不一致），且缺乏 `Order` 歷史事件重播保留時間戳的直接驗證測試。 |
| **4. 交易與重試一致性（Transaction / Retry Consistency）** | **1.5 / 2.0** | `ApplyGoodsReceiptUseCase` 與庫存 Outbox、採購鎖定更新方向正確。扣 **0.5 分**：Procurement 三支 Use Case 將 `clock.GetUtcNow()` 置於 `CommitAsync` 的 `decide` 委派內，若底層引入交易重試會導致同一次操作產生不同時間戳；既有 `OrderEventCommitter` 的 `MAX(Version)` 樂觀鎖檢查位於交易外（TOCTOU 風險）。 |
| **5. 回歸檢查（Regression Checks）** | **1.4 / 2.0** | 多數核心 Use Case（含 UUIDv7 前綴、毫秒截斷、重複收貨、軟刪除持久化）已有紮實測試。扣 **0.6 分**：`UnknownStore` 移除 `ApplyOutcomeAsync` 後失去快速失敗斷言；`src/Directory.Build.props` 未加入 `AGGREGATE-CLOCK-001` 自動靜態防線且未涵蓋 `samples/`；`ShipOrderUseCase`、`DeliverOrderUseCase`、`PostgresInventoryGoodsReceiptStore` 領域事件派發、`ReconcilePurchaseUseCase` 與 `MarkUnknown` 路徑缺少時間驗證。 |
| **總分** | **8.0 / 10.0** | **高品質重構，核心原則落地完整；補齊 Procurement Port 邊界／測試防護、`PurchaseOrder` UTC 正規化、`OrderEventCommitter` 時間與交易一致性，以及靜態防線後可達 9.5+。** |
