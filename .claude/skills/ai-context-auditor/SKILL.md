---
name: ai-context-auditor
description: "Assess selected AI collaboration context for evidence-backed findings or compare identified before/after subjects while keeping the subject read-only. Use for context assessment, not initialization or maintenance edits; export a report only when requested."
---

# ai-context-auditor

Claude entry for `ai-context-auditor@0.1.0`: read [the installed skill](../../../.ai/core/skills/ai-context-auditor/SKILL.md).
Resolve its [metadata](../../../.ai/core/skills/ai-context-auditor/skill-package.yaml) with the installed skill directory
as the explicit `package_root`.

This package declares `configuration: null`. It needs no framework configuration file or managed record store. Obtain only the target inputs required by the selected operation.

Selected installed resources:

- [references/audit.md](../../../.ai/core/skills/ai-context-auditor/references/audit.md)

For the selected operation, read its declared instructions when `execution: instruction`; use its declared tool when `execution: tool`.

Apply runtime requirements to their declared `for_operations`; an unavailable requirement leaves those operations unavailable.
