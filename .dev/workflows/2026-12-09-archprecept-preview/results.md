# ArchPrecept 0.2.0-preview.1 消費端試驗

2026-12-09 在 `experiment/archprecept-0.2.0-preview.1` 執行，起點為 `main@8b92081`。先在 `b909c85` 完成 AICF 升級與 ArchPrecept 0.1.0 基準建置，再更新套件。兩次建置使用相同產品與測試原始碼、XML profiles、診斷嚴重性和 .NET SDK 11.0.100。

## AICF 安裝

以官方 0.24.1 發行封存檔及其搭配的引擎，從 0.24.0 的 saved selection 衍生候選並完成 `inspect → plan → apply → inspect`。升級計畫更新 18 個受管理檔案，保留其餘 234 個。安裝後的 252 個受管理檔案及 41 個專案輸入通過完整性檢查。官方 reader 讀回 91 個資源、44 個 bindings 與 40 個 authority selectors。新 lock 的 SHA-256 為 `be6fd33fba30b97a28b90e1e2ec8e505e3fc9fee0ea3758531b97b99e6fbfd99`。[官方發行說明](https://github.com/YuChia-Wei/ai-collaboration-framework/releases/tag/v0.24.1)

## NuGet 套件與建置

28 個 MSBuild 檔案中的 45 個直接引用均固定到 `[0.2.0-preview.1]`，涵蓋 Analyzer、Application、Application.Messaging、Domain、Domain.EventSourcing 和 Messaging。逐一核對 solution 內 40 個專案的還原結果，25 個 `src/` 專案都解析到預覽版 Analyzer。6 種套件的本機 NuGet 來源紀錄均指向 nuget.org，nuspec 的來源 commit 均為 `12178017987835bb5b903639faa7d11805cbd3c5`。Orders Domain 的 MSBuild 求值也讀到了 repository 與 project XML。[預覽版發行說明](https://github.com/YuChia-Wei/ArchPrecept/blob/v0.2.0-preview.1/docs/releases/0.2.0-preview.1.md)

兩次皆執行 `dotnet build MQArchLab.slnx -c Release --no-incremental`。

| ArchPrecept | 建置結果 | 警告 |
| --- | --- | --- |
| 0.1.0 | 0 個錯誤 | 21 個既有警告，含 CS8618、NU1902、xUnit1051、xUnit3003 |
| 0.2.0-preview.1 | 0 個錯誤 | 原有警告加上 7 個 APDDD1029，共 28 個 |

7 個新增警告都是聚合直接讀取 `DateTime.UtcNow` 以產生領域事件的時間戳記。下列行號以本次試驗的原始碼為準。

| 聚合 | 回報位置 | 操作 |
| --- | --- | --- |
| [Order](../../../src/Order/DomainCore/SaleOrders.Domains/Order.cs) | 34、79、95、111 | 建立、取消、送達、出貨 |
| [Product](../../../src/Product/DomainCore/SaleProducts.Domains/Product.cs) | 24、33、43 | 建立、刪除、更新 |

## APDDD1030 對照

隔離編譯案例使用相同的 repository XML 與 Products Domain XML，並將 `ArchPrecept.Contracts.Domain` 固定在 0.1.0。案例讓 `Product : AggregateRoot<Guid>` 暴露 `public TimeProvider Clock => TimeProvider.System;`，另由建構式傳入 `DateTimeOffset`。

| 程式與 Analyzer | 預期及實際觀察 |
| --- | --- |
| 原案例，0.1.0 | 編譯成功 |
| 同一份原始碼，0.2.0-preview.1 | 編譯失敗，屬性宣告處出現 1 個 APDDD1030 error |
| 移除該屬性，0.2.0-preview.1 | 編譯成功 |

## 服務回歸

以獨立 PostgreSQL 與 Kafka 啟用外部測試設定，再執行 `dotnet test MQArchLab.slnx -c Release --no-build`。10 份 TRX 合計 **233 通過、0 失敗、0 略過**，包含 6 個跨領域商務流程與 16 個 EF Core／Wolverine 案例。[測試設定](../../../tests/README.md) · [EF Core／Wolverine 範例](../../../samples/EfCoreWolverine/README.md)

## 業務時間修正與審查

`e20cd08` 將業務時間移交應用層，包含庫存事件及採購狀態轉換的取時路徑。沿用相同的分析器與設定重新建置，7 個 APDDD1029 警告歸零。完整服務回歸增至 235 項，全部通過。[固定版本審查與架構評分](../../assessments/ASM-20261209-001/report.md)
