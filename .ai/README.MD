# AI collaboration resources

This project-owned entry describes the selected framework resources. Product
facts and adopted rules belong to this repository; see the
[project guide](../AGENTS.md), [saved installation selection](project/installation.json)
and [resource index](INDEX.MD).

- [Managed skills](core/skills/) and [knowledge](core/knowledge/) are installer-owned.
  Select an installed operation through the [Codex](../.agents/skills/) or
  [Claude](../.claude/skills/) entries and the saved installation selection.
- [Installation selection](project/installation.json) records the selected packages,
  adapters and target knowledge bindings. [framework.lock](framework.lock) is the
  installer-generated inventory; never hand-edit it.
- [Project configuration](project/framework.json) preserves selected artifact stores
  and write-root constraints. It is separate from the optional
  [product inventory](../.dev/project-config.yaml).
- [Custom roles](project/roles/README.md) and the
  [experimental promotion skill](project/skills/standards-promotion-experimental/SKILL.md)
  remain project-owned. Their presence does not prove invocation or acceptance.

The initialized root entries, indexes and guides are project-owned documents.
A framework upgrade does not automatically replace their rules or product facts.
The [0.19.0 local trial results](../.dev/workflows/2026-10-04-framework-019-init/results.md)
record the installation and init 0.2.0 trial within their original scope; they do
not establish current runtime acceptance or main integration.

## Python and PyYAML

Check the selected operation's `runtime` and `for_operations` in its
`skill-package.yaml`. Reading instructions for an audit or a documentation
edit does not require Python. For a Python tool, start with `uv` in the
intended project or virtual environment. These PowerShell examples use
the AICF installer's isolated mode. Use `-I` only for operations that
require isolation. For other tools, check imports with their actual flags.

```powershell
$pythonExe = uv python find --offline --no-python-downloads
if ($LASTEXITCODE -eq 0 -and $pythonExe) {
    & $pythonExe -I -B -c "import sys; print(sys.executable, sys.version)"
} else {
    uv python list --only-installed
}
```

Once the interpreter is resolved, check PyYAML only if required.
Compare the versions with the operation's declared requirements.

```powershell
uv pip show --offline --python $pythonExe PyYAML
& $pythonExe -I -B -c "import yaml; print(yaml.__version__, yaml.__file__)"
```

If discovery or import fails, check `$env:VIRTUAL_ENV` and compare it with
the interpreter returned by `uv python find`. For a known environment, set
`$pythonExe` to its interpreter and repeat the checks. A missing `python3`
alias does not establish that Python is unavailable. If `uv` itself is
unavailable, check the selected environment directly. Report the actual
missing dependency or version only after these checks. Run the tool with
the verified interpreter and its required flags. Other declared dependencies
still apply.
