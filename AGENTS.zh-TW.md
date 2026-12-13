# AGENTS.md

[English](AGENTS.md)

英文版是本專案的協作依據，繁體中文譯本須與英文版的結構及規範含義一致。優先順序依序為使用者直接授權、適用範圍內最深層的 `AGENTS.*` 指南、本指南、一般文件。子目錄指南只管轄該目錄及其下層。

## 從任務開始

先確認請求、Git 分支與工作樹、本指南，以及具名的 Issue 或交付物。其餘資料依任務需要讀取。

| 任務 | 閱讀或查核 |
| --- | --- |
| 理解產品 | [產品 README](README.md)、[領域概覽](.dev/requirement/distributed-commerce-bounded-context-overview.md)、[架構](.dev/ARCHITECTURE.md) |
| 修改行為或測試 | [行為基準](.dev/requirement/reconstructable-system-baseline.md)、相關[領域規格](.dev/specs/domains/)與[測試規格](.dev/specs/tests/)、[操作指南](.dev/operations/README.MD)及[目標規則](.dev/ai-context/TARGET-ENGINEERING-RULES.md) |
| 確認政策與驗證設定 | [目標規則](.dev/ai-context/TARGET-ENGINEERING-RULES.md)、[專案設定](.dev/project-config.yaml)及適用的操作指南 |
| 開始小型唯讀或文件任務 | [第一項工作指南](.dev/guides/first-task.md)中的範例、工作目錄、前提及尚未執行的指令 |
| 尋找專案紀錄或 AI 資源 | [專案索引](.dev/INDEX.md)及 [AI 資源索引](.ai/INDEX.MD) |

需要產品事實時，請將架構、專案設定、相關需求、規格與操作指南對照 `MQArchLab.slnx`、專案檔、原始碼、測試、Compose 及目前的 `.dev/` 紀錄。若與產生的清單有出入，以上述來源為準。不得把框架來源專案的產品事實帶入本實驗室。探索程式碼時優先使用最新且可用的 code graph，重要結論以 Git 追蹤的檔案核對，有缺漏時再直接搜尋。

## 專案決策

- Products、Orders、Inventory、Procurement 是四個業務領域。SupplierSandbox 和 SupplierMock 示範外部系統。兩個 Vue 前端及 YARP 是現行應用介面。
- Inventory 使用 EF Core 及既定的庫存與預留 outbox 邊界。Products 與 Orders 維持 Dapper。Orders 採用事件溯源。Procurement 和供應商實驗請依各自的需求及操作指南處理。
- 使用純 xUnit v3，保留可辨識的 Given-When-Then 步驟。明確不採用 BDDfy 的決定仍有效。Moq 或 NSubstitute 依實際測試專案選擇。
- [ArchPrecept 0.2.0](.dev/guides/archprecept.md) 提供 `src/` 下的架構診斷。已退役的 AICF analyzer 及 runtime-validation 專案維持停用。可重用範例、原始碼引入及範本須經明確採用。

## 選擇技能與輸入

依[已儲存的 AICF 0.25.1 選配](.ai/project/installation.json)及已採用的路由選擇操作。讀取已安裝的 [Codex](.agents/skills/) 或 [Claude](.claude/skills/) 原名入口，只載入該操作需要的參考。安裝器負責[安裝清單](.ai/framework.lock)與受管投影，嚴禁手改 lock。安裝本身不能證明規則適用或驗證通過。

[目標工程規則](.dev/ai-context/TARGET-ENGINEERING-RULES.md)持有 14 條規則、20 條請求路由、四項客製及 Git 邊界。執行 .NET 工作前，先解析適用的目標規則與已選定的知識綁定。使用通用技能時須保留這些適用條件，並揭露專項涵蓋不足之處。

- 唯讀稽核使用 `ai-context-auditor`，已授權的維護或遷移使用 `ai-context-governance`。套用框架變更前須先核對目標專案的權威來源。
- 依請求使用 `ai-context-init@0.2.8` 補齊缺口或更新事實，沿用既有含義及本指南的基準。安裝不會執行初始化。舊版 init 與 `ai-context-upgrader` 實作維持退役。
- 架構、GWT 設計、審查、需求、規格、問題框架、實作與符合性驗證選用對應技能。決策、經驗與 PR 紀錄分別使用 `adr-author`、`lesson-author`、`pr-author`。舊版 `adr`、`lesson`、`pr` 實作維持退役。
- 需要開發階段協調與專業交接時使用 `software-development-orchestrator`。專案自有的[推廣實驗](.ai/project/skills/standards-promotion-experimental/SKILL.md)只供明確選定的試驗使用。它不屬於官方 lock 或發布成品，用途與行為驗收仍待完成。

### Python 與 PyYAML

只檢查所選操作需要的依賴。先執行 `uv python find`。若需要 PyYAML，使用 `uv pip show --python <resolved-python> PyYAML`，再以同一個解譯器按要求的執行模式驗證匯入。找不到指令或套件時，先核對預定環境再判定是否受阻。詳見 [PowerShell 檢查步驟](.ai/README.MD#python-and-pyyaml)。

## 授權與驗證

遵循[團隊 Git 規則](.dev/TEAM-GIT-FLOW-RULES.MD)及[提交訊息與歸屬規範](.dev/ai-context/TARGET-ENGINEERING-RULES.md#target-git-message-and-attribution-contract)。保留 Issue-first 授權、LF、限定範圍的 `.codex/agents` 追蹤、實際模型與執行環境歸屬，以及唯一的歷史 Git 例外。實質修改工作流程前先建立專用分支。有合適驗證器時，從檔案驗證完整提交訊息。

需要持久協調或接續工作時，使用負責該任務的技能和[工作流程紀錄](.dev/workflows/)。保留歷史格式與結果、無關修改和使用者資料。整合依目前使用者授權及目標 Git 規則執行。

先訂出可觀察的驗收條件，再執行最小且有意義的檢查。區分 `passed`、`failed`、`blocked`、`deferred` 及 `not-applicable`。獨立審查、CI、實際執行、套件安裝、規則採用、push、PR、merge、Issue 或 Project 狀態、標籤與發布須分別回報。範例、靜態檢查及 fixture 不能證明產品已執行。框架准入、例行本機及 CI 門檻與專案本機提交驗證器仍未設定。

## 語言與入口

代理執行契約優先使用英文。人類閱讀的指南可用繁體中文（台灣）。[README.md](README.md) 和 [README.en.md](README.en.md) 介紹產品。[CLAUDE.md](CLAUDE.md) 指向本指南。執行環境入口反映已安裝的套件，不另訂政策。

## 僅供歷史查考，不觸發執行

[2026-10-04 試驗](.dev/workflows/2026-10-04-framework-019-init/results.md)只記錄當時的本機安裝與初始化，未授權目前的整合或推送。Issue #22 僅授權一次 RC2 破壞性替換。當時的 S6、runtime 與升級／復原試驗須維持 `deferred-by-owner`。此例外不啟用 CI。RC1 的 metadata、wrapper 與備份均無現行權威。
