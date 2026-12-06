# Current System Extension

This file records the implemented scope added after the three-context reconstruction baseline. It is a navigation and source-binding record, not a complete replacement for the versioned machine-readable reconstruction contracts.

## Current additions

| Area | Current source authority | Operating reference |
| --- | --- | --- |
| Procurement business context: quote, purchase, reconciliation, partial receipt | `src/Procurement/`, `src/BC-Contracts/Lab.BoundedContextContracts.Procurement/`, `tests/Procurement.Tests/` | `../operations/procurement-supplier-lab.md` |
| Fixed supplier HTTP profiles, sandbox, WireMock.Net and Microcks | `src/Procurement/DomainCore/Procurement.Infrastructure/HttpSupplierGateway.cs`, `samples/SupplierSandbox/`, `samples/SupplierMock/`, `docker-compose/docker-compose.procurement.yml` | `../operations/procurement-supplier-lab.md` |
| First committed receipt to Inventory | `GoodsReceived` contract, Procurement source outbox, `src/Inventory/Presentation/InventoryControl.Consumer/Messaging/GoodsReceivedHandler.cs` | `../operations/event-catalog.md`, `../operations/mq-topology.md` |
| Internal Web/Admin frontends and YARP paths | `src/Frontend/Web/`, `src/Frontend/Admin/`, `docker-compose/docker-compose.frontend.yml`, gateway route config | `../operations/commerce-frontend.md` |

The current solution contains 25 `src/` projects, five `samples/` projects, and ten `tests/` projects, including the cross-context commerce flow suite. The original reconstruction `project-manifest.json`, HTTP/message/persistence/runtime contracts, coverage matrix, and acceptance procedure describe an earlier three-context target. They do not specify Procurement, supplier simulation, the two frontends, or their complete acceptance gates. The [Procurement specification set](domains/procurement/README.md), added on 2026-09-29 and bound to source revision `179b3e12bb1e5f1c67cee3158ccd414bd9a8b6a5`, now documents its aggregate, six operations, HTTP contract, supplier adapter, persistence and receipt messaging. The [formal test entry](tests/procurement/README.md) maps the original scenario IDs to test-source presence and remaining verification targets. These additions do not rewrite the earlier machine-readable reconstruction contracts. A full source-independent rebuild of all additions still needs complete reconstruction contracts and verification; this document does not claim that those gates have passed.

## 從採購收貨到銷售履約

業務人員先建立商品，倉管以同一 ProductId 初始化庫存。採購人員以供應商 SKU 詢價並下採購單。若送單結果不確定，採購人員用原 ClientRequestId 確認供應商是否接單。供應商接單只確認供貨承諾；實際貨品抵達後，倉管才能登錄收貨。Procurement 會保存收貨與待發送的 GoodsReceived。Inventory 收到後，以 ReceiptId 辨識同一收貨並更新該商品的可用量。[採購狀態](domains/procurement/entity/purchase-order-spec.md) · [收貨契約](tests/cross-domain/procurement-inventory-receipt.test-spec.md)

客戶下單時，Orders 向 Inventory 預留數量。假設起初有 2 件、客戶要 5 件、已登錄部分收貨 3 件。入庫訊息尚在途中時，預留失敗。Inventory 入帳後，庫存達 5 件，新的下單操作可以成功。已拒絕的 OperationId 保留原結果，重送它仍然失敗。訂單成功後，出貨、交付與取消沿用 Orders 的狀態轉換及原因規則。這條歷程採用既有規則，補貨數量與先後順序是測試選定的起點。[預留契約](tests/cross-domain/order-inventory-reservation.test-spec.md) · [操作相依測試](tests/cross-domain/commerce-operation-dependencies.test-spec.md)
