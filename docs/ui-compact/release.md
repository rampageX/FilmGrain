# Compact release isolation

- Classic `master`, existing release tags, artifacts and latest Release remain untouched.
- Compact candidate commits build only on `ui/compact`, with `Program.BuildLabel=Compact` validated in source and binary. The common Windows build core accepts explicit `-Edition Compact`; default Stable naming and validation remain intact.
- Candidate artifact filenames include a commit suffix. Formal Compact releases use `v<base>-compact.<revision>` and a matching ZIP filename, with `--latest=false`. A tag push is the explicit publication trigger, not an ordinary branch push. Tag must match the numeric source base version and belong to the Compact branch.
- Compact uses the dedicated workflow; the Classic release workflow is master-only. No tag or Release has been created. Use separate installation directories; existing single-instance behavior and configuration schema remain unchanged.
