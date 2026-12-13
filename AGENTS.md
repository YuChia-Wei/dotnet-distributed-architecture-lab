# AGENTS.md

[繁體中文（台灣）](AGENTS.zh-TW.md)

This English guide is canonical. Keep its Traditional Chinese translation aligned in structure and meaning. Direct user authorization takes precedence, followed by the deepest applicable `AGENTS.*` guide, this file and general documentation. Each deeper guide governs its own subtree.

## Start with the task

Check the request, Git branch and worktree, this guide and any named Issue or artifact. Load the relevant sources as needed.

| Task | Read or verify |
| --- | --- |
| Understand the product | [Product README](README.md), [context overview](.dev/requirement/distributed-commerce-bounded-context-overview.md), [architecture](.dev/ARCHITECTURE.md) |
| Change behavior or tests | [Behavior baseline](.dev/requirement/reconstructable-system-baseline.md), relevant [domain](.dev/specs/domains/) and [test](.dev/specs/tests/) specs, [operations](.dev/operations/README.MD) and [target rules](.dev/ai-context/TARGET-ENGINEERING-RULES.md) |
| Check policies and gate settings | [Target rules](.dev/ai-context/TARGET-ENGINEERING-RULES.md), [project settings](.dev/project-config.yaml) and the applicable operation guide |
| Start a small read-only or documentation task | [First-task guide](.dev/guides/first-task.md) for examples, working directory, prerequisites and unrun commands |
| Find project records or AI resources | [Project index](.dev/INDEX.md) and [AI resource index](.ai/INDEX.MD) |

When product facts matter, check architecture, project settings, relevant requirements, specifications and operations against `MQArchLab.slnx`, project files, source, tests, Compose and current `.dev/` records. These sources take precedence over generated inventory. Keep framework-source product facts out of this lab. Prefer a fresh code graph for discovery, verify material claims in tracked files and use direct search for gaps.

## Project decisions

- Products, Orders, Inventory and Procurement are the four business contexts. SupplierSandbox and SupplierMock illustrate external systems. The two Vue frontends and YARP are current application surfaces.
- Inventory uses EF Core with its stock and reservation outbox boundaries. Products and Orders retain Dapper. Orders uses event sourcing. Follow the specific requirements and operation guides for Procurement and the supplier lab.
- Use plain xUnit v3 with recognizable Given-When-Then steps. The explicit BDDfy opt-out remains in force. Select Moq or NSubstitute from the actual test project.
- [ArchPrecept 0.3.0](.dev/guides/archprecept.md) supplies architecture diagnostics under `src/`. The retired AICF analyzer and runtime-validation projects stay inactive. Reusable examples, source includes and templates require explicit adoption.

## Choose a skill and its inputs

Use the [saved AICF 0.25.1 selection](.ai/project/installation.json) and adopted routes to select an operation. Read its original-name [Codex](.agents/skills/) or [Claude](.claude/skills/) entry and only the references it needs. The installer owns the [inventory lock](.ai/framework.lock) and managed projections. Never edit the lock by hand. Installation alone establishes neither rule applicability nor validation.

[Target engineering rules](.dev/ai-context/TARGET-ENGINEERING-RULES.md) own the 14 rules, 20 request routes, four customizations and Git boundaries. Before .NET work, resolve the applicable target rules and selected knowledge bindings. Preserve their predicates when following generic skills and disclose missing specialist coverage.

- Use `ai-context-auditor` for read-only findings and `ai-context-governance` for authorized maintenance or migration. Reconcile target authority before applying framework changes.
- Use `ai-context-init@0.2.8` on request to fill gaps or refresh facts. Reuse existing meaning and this baseline. Installation does not run initialization. The legacy init and `ai-context-upgrader` implementations stay retired.
- Select the matching skill for architecture, GWT design, review, requirements, specifications, problem frames, implementation and compliance. Use `adr-author`, `lesson-author` and `pr-author` for their records. The old `adr`, `lesson` and `pr` implementations stay retired.
- Use `software-development-orchestrator` for needed stages and specialist handoffs. The project-owned [promotion experiment](.ai/project/skills/standards-promotion-experimental/SKILL.md) requires explicit trial selection. It remains outside the official lock and release products, with purpose and behavior acceptance pending.

### Python and PyYAML

Only check dependencies required by the selected operation. Start with `uv python find`. When PyYAML is required, use `uv pip show --python <resolved-python> PyYAML` and verify the import with that same interpreter in the required execution mode. If a command or package is missing, check the intended environment before reporting a blocker. See the [PowerShell checks](.ai/README.MD#python-and-pyyaml).

## Authorization and validation

Follow [team Git rules](.dev/TEAM-GIT-FLOW-RULES.MD) and the [commit and attribution contract](.dev/ai-context/TARGET-ENGINEERING-RULES.md#target-git-message-and-attribution-contract). Preserve Issue-first authorization, LF, scoped `.codex/agents` tracking, actual model/runtime attribution and the sole historical Git exception. Use a dedicated branch before material workflow edits. Validate the complete message from a file when a suitable validator is available.

For durable coordination or continuation, use the owning skill and [workflow records](.dev/workflows/). Preserve historical formats, outcomes, unrelated edits and user data. Integration follows current user authorization and target Git rules.

Define observable acceptance criteria and run the narrowest meaningful checks. Distinguish `passed`, `failed`, `blocked`, `deferred` and `not-applicable`. Report independent review, CI, runtime execution, package installation, rule adoption, push, PR, merge, Issue or Project state, tags and publication separately. Examples, static checks and fixtures do not establish product execution. Framework admission, routine local and CI gates and the target-local commit validator remain unconfigured.

## Language and entry points

Prefer English for agent contracts. Human guides may use Traditional Chinese (Taiwan). [README.md](README.md) and [README.en.md](README.en.md) introduce the product. [CLAUDE.md](CLAUDE.md) points here. Runtime entries project the installed package and do not define additional policy.

## NOT AN EXECUTION TRIGGER / historical context only

The [2026-10-04 trial](.dev/workflows/2026-10-04-framework-019-init/results.md) records local installation and initialization only. It grants no current integration or push authority. Issue #22 authorized one destructive RC2 replacement. Keep its S6, runtime and upgrade/recovery experiments marked `deferred-by-owner`. The exception does not activate CI. RC1 metadata, wrappers and backups have no current authority.
