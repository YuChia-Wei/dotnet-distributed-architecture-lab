# AICF 0.25.1 協作文件與入口稽核

基準為 `f29206c8201531e085a963eee9842de6969ad91d`。以 `ai-context-auditor@0.1.1`
唯讀檢查 55 份文件，包括 38 個技能入口和 17 份根目錄、導覽、角色及規範文件。
核對 Git 追蹤的實際路徑、482 個本機 Markdown 連結及明列的操作路徑。
當時另有未追蹤的安裝器 guard。未測外部網址、用戶端載入或產品行為。

## 需要修正的入口

1. 兩個 `standards-promotion-experimental/SKILL.md` 的第 13–14 行共有四個失效連結。
   Claude 的 `context-translator.md` 第 11 行也要求讀取舊路徑。
   試驗或翻譯一旦被明確選用，就會找不到原稿。現有原稿在
   [專案技能](../../../.ai/project/skills/)與[角色](../../../.ai/project/roles/)下。
   建議只更正路徑，保留試驗範圍、權限和模型。
2. [專案索引](../../INDEX.md)將 v0.17 保存範例當成測試入口。
   範例包含 BDDfy 預設值，專案則已選擇純 xUnit v3。建議直接連到
   [測試規則](../../ai-context/TARGET-ENGINEERING-RULES.md#test-gwt-001)和
   [執行條件](../../../tests/README.md)，原試驗文件留存供查考。
3. 工程規範第 36 行仍指稱 ArchPrecept 0.1.0。
   [Orders 專案](../../../src/Order/DomainCore/SaleOrders.Domains/SaleOrders.Domains.csproj)
   已將事件溯源契約固定為 0.2.0。建議直接引用套件宣告，避免重複維護版本。

## 可精簡的內容

兩個測試規則的步驟與範例逐字相同，但強度及適用條件不同。
可保留兩個 ID 和各自前提，讓兩者引用同一份完整條文。
英文 AGENTS 與繁中譯本的讀者不同，維持並列。專案索引和第一項工作指南
可按任務分流，避免互相要求先讀對方。

原入口沒有說明 Python 解譯器的選擇方式。依使用者的操作要求，建議在需要時
先用 `uv` 查找，從同一環境確認 PyYAML。唯讀稽核本身沒有此依賴。
以上結論限於所查資料與專案決策，未做跨模型行為比較。
