# 商務操作流程的功能相依測試

這組測試回答「採購進來的貨，何時能賣給客戶？」。同一個 ProductId 串起商品、採購、庫存與銷售訂單。測試從正式 use case 建立資料，以固定的業務數字校驗資料庫讀值、訊息身分與聚合狀態。各案例有獨立資料庫，可單獨或換序執行。[產品行為與規則來源](../../current-system-extension.md#從採購收貨到銷售履約) · [可執行測試](../../../../tests/CommerceFlow.Tests/)

## 從一筆業務追蹤相依關係

| 操作 | 進行前需要什麼 | 可驗證的結果和拒絕條件 |
| --- | --- | --- |
| 建立商品 → 初始化可售庫存 | 作業者用商品 ID 明確建立 Inventory 項目 | 可指定初始量。只有商品、還沒有庫存時，預留會留下找不到庫存的失敗結果。 |
| 取得報價 → 向供應商送單 → 查明不確定結果 | 固定 supplier profile、SKU、數量、幣別與 ClientRequestId | 供應商已接單但回覆遺失時，以原 key 查單；尚未確認時拒絕收貨。確認採購後，可售庫存仍是原值。 |
| 登錄收貨 → 投遞 GoodsReceived → 入庫 | 已接受的採購、正數且未超過餘額的收貨、已初始化的庫存 | 分批收貨改變採購狀態。Inventory 消費訊息後才加庫存；同一收貨重送只入帳一次。缺少庫存時可在初始化後重送。 |
| 下單 → 向 Inventory 預留 → 保存銷售訂單 | 呼叫端提供 OperationId、ProductId 與數量，Inventory 須有足量庫存 | 失敗時庫存維持原值，Orders 的 stream、讀取模型及 outbox 均為空。成功才提交 OrderPlaced 與訂單。 |
| 出貨 → 交付 → 重新讀取 | 已有訂單，各狀態變更需提供原因 | 重複出貨只占一次事件。重播後保留訂單明細，狀態為 Delivered，無待提交事件。取消屬另一操作；下游庫存補償需另有已採用的 consumer 規則。[訂單狀態決策](../../../adr/ADR-001-reasoned-order-state-transitions.md) |

商品修改／刪除／查詢、人工增減／回補庫存、取消訂單、採購清單與明細各有獨立的既有案例。它們是這條主線的其他操作入口。前台與管理後台透過 YARP 使用相同 API；商品診斷訊息與供應商 mock 控制面由各自操作手冊涵蓋。[商品與庫存規格](../../domains/) · [取消訂單](../order/use-cases/cancel-order.test-spec.md) · [採購操作](../procurement/use-cases/purchase-operations.test-spec.md) · [前後台](../../../operations/commerce-frontend.md)

### 規則與數字的來源

F1–F5 是本測試組的案例編號。預留成功、拒絕及重送結果以 [SYS-004、ORD-005、INV-005 與 INT-001–005](../../../requirement/reconstructable-system-baseline.md) 及[跨域預留規格](order-inventory-reservation.test-spec.md)為準。採購案例沿用 [P04、R01、R03、R06、R07](../procurement/README.md) 的限制。案例數字由起始數量、實收與實際預留手算，例如 F1 結存為 2 + 3 − 5 + 2 = 2。測試分別用獨立查詢、持久化事件、庫存帳本或錯誤代碼比對預期。執行結果由每次測試輸出提供。

## 案例與獨立預期值

| 案例 | Given | When | Then |
| --- | --- | --- | --- |
| F1 補貨解鎖新訂單 | 從商品查詢讀回品名與單價 20，初始化 2 件；客戶要 5 件，供應商接受採購 5 件 | 先登錄部分收貨 3 件，暫停投遞，嘗試下單。投遞後重送同一操作，再用新 OperationId 下單。最後收餘下 2 件 | 投遞前庫存 **2**，第一次拒絕。投遞後庫存 **5**，原操作仍拒絕。新訂單成功後庫存 **0**；事件重建可讀到同商品、5 件、總額 100。最後採購累收 **5**，Inventory 結存 **2**。[四領域測試](../../../../tests/CommerceFlow.Tests/ReplenishmentToSaleTests.cs) |
| F2 不確定的送單結果與缺少庫存 | 供應商記錄送單但回覆遺失，Inventory 沒有這項商品的庫存 | 試圖收貨，以原 key 查明結果，登錄收貨 2 件並投遞。初次投遞失敗後初始化為 0 再投遞 | 未確認時為 SubmissionUnknown，收貨遭拒。查單後轉 Accepted。首次消費失敗後 ledger、庫存 outbox 均無資料；重試後庫存 **2**。[採購入庫測試](../../../../tests/CommerceFlow.Tests/Procurement/ProcurementReceiptFlowTests.cs) |
| F3 防止重複入帳與超收 | 起始 20 件、採購 10 件 | 先收 6 件；餘 4 件時試收 5 件。重送同筆收貨與同一則訊息，最後收 4 件 | 入庫前仍是 **20**，第一次入庫後 **26**。超收被拒；重播不增加收貨數量或庫存。最後採購為 Received，累收 **10**，庫存 **30**。[採購入庫測試](../../../../tests/CommerceFlow.Tests/Procurement/ProcurementReceiptFlowTests.cs) |
| F4 訂單履約與重建 | 起始 5 件，以單價 15 訂 2 件 | 預留成功，重播預留，出貨兩次並交付 | 庫存 **3**，只有一筆庫存 outbox。三筆訂單事件重建 Delivered、版本 **3**，總額 **30**，待提交事件為空。[履約測試](../../../../tests/CommerceFlow.Tests/OrderFulfillmentTests.cs) |
| F5 下單失敗的兩種原因 | 有商品但沒有庫存列，或庫存僅 1 件 | 嘗試買 2 件 | Inventory 分別記錄 InventoryItemNotFound、InventoryIsNotEnough；Orders 兩者都拒絕。資料庫仍分別為缺列或 **1**，訂單及待送事件均未建立。[拒絕測試](../../../../tests/CommerceFlow.Tests/OrderFulfillmentTests.cs) |

F1、F4 使用正式建構子和事件歷史；F2、F3 在兩個操作之間從採購快照呼叫 `PurchaseOrder.Restore`。直接把狀態設成 Accepted 或 Delivered，會跳過這些案例要驗的前置依賴。數量、訂單金額與預期版本都是案例給定的常數。[聚合實作與採用現況](../../../guides/archprecept.md)

## SQLite、快取與訊息的驗證界線

| 邊界 | 本組測試如何運作 | 需要真實服務才能回答的問題 |
| --- | --- | --- |
| 資料庫 | Products、Orders、Inventory、Procurement 各用獨立 in-memory SQLite。前兩者透過 Dapper、Inventory 透過 EF Core。採購操作使用 SQLite 實作持久化介面，從快照還原聚合，自行建立並序列化 GoodsReceived，與收貨一起提交。正式 Procurement outbox 的欄位映射由 PostgreSQL 測試驗證。SQLite 轉接 PostgreSQL 的型別轉換與鎖語法。 | PostgreSQL 的列鎖、併發、JSONB、原生 migration 及真實交易失敗。請使用各領域的 PostgreSQL 測試。 |
| 訊息 | Orders 的正式 gateway 透過 Wolverine 在同一 process 執行 Inventory request/reply。收貨使用可控制投遞時點的 FIFO，從已提交資料讀取序列化訊息，再呼叫正式 GoodsReceivedHandler；消費失敗的訊息可重送。 | Kafka 分區順序、consumer group、broker 重啟、Wolverine relay 及 RabbitMQ 相容性。FIFO 足以回答「何時入帳、重送有幾次效果」；broker 行為由外部 profile 驗證。 |
| 快取 | 目前這些 use case 直接從 repository／查詢模型讀取。測試使用獨立 scope 讀回 SQLite；訊息佇列與冪等帳本各有自己的職責。 | 目前沒有應用快取、TTL 或失效契約。若引入快取，再依正式介面用 in-memory cache 驗證 miss、命中與寫入後失效。 |
| 供應商與呈現層 | 正式 HttpSupplierGateway 使用受控的 HTTP 回應來製造回覆遺失。測試從 application use case 驅動。 | Sandbox、WireMock、Microcks、YARP／瀏覽器與實際 HTTP 部署另有[操作手冊](../../../operations/procurement-supplier-lab.md)和[前台驗證](../../../operations/commerce-frontend.md)。 |

從 repo 根目錄執行 `dotnet test tests/CommerceFlow.Tests/CommerceFlow.Tests.csproj -c Release` 即可重跑 F1–F5。外部服務的既有測試載於[測試執行說明](../../../../tests/README.md)、[預留契約](order-inventory-reservation.test-spec.md)及[收貨契約](procurement-inventory-receipt.test-spec.md)。
