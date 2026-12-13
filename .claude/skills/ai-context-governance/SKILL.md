---
name: ai-context-governance
description: "Propose or apply bounded edits to existing project-owned AI context. Use for requests to simplify instructions, reconcile conflicting rules or maintain document responsibilities, precedence and navigation. Preserve custom content and protected managed files."
---

# ai-context-governance

Claude entry for `ai-context-governance@0.1.4`: read [the installed skill](../../../.ai/core/skills/ai-context-governance/SKILL.md).
Resolve its [metadata](../../../.ai/core/skills/ai-context-governance/skill-package.yaml) with the installed skill directory
as the explicit `package_root`.

This package declares `configuration: null`. It needs no framework configuration file or managed record store. Obtain only the target inputs required by the selected operation.

Selected installed resources:

- [references/maintenance.md](../../../.ai/core/skills/ai-context-governance/references/maintenance.md)
- [references/simplification.md](../../../.ai/core/skills/ai-context-governance/references/simplification.md)

For the selected operation, read its declared instructions when `execution: instruction`; use its declared tool when `execution: tool`.

Apply runtime requirements to their declared `for_operations`; an unavailable requirement leaves those operations unavailable.
