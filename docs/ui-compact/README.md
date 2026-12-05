# FGS Compact UI

Independent edition branch `ui/compact`, based on accepted v5.2.06 (`8f3cbd9aeec276b94f56a3cb97e05381da6762a3`) and documentation-only master `38b80812eff05461d43e1abe4c4a93159e279b1e`.

- Keep master and Classic releases untouched. Do not merge Compact UI into master.
- Reuse the existing WinForms theme, controls and production core. No new configuration schema, defaults, event handlers, command generation, rendering or dependencies.
- Initial pass: neutral dark palette, checked glyph, group divider, shorter header and parameter rows. No claim of completed layout redesign or DPI validation.
- Next: inspect every main panel and dynamic control, apply compact rows without changing semantics, compare actual commands and configuration, validate keyboard and DPI, then build and test on Windows.
- Independent release candidate packaging and tag must identify Compact and must not replace the Classic Stable release or mark itself as the repository's latest Classic release. No publication until acceptance.
